# Feature Spec 04: Reliability (outbox, idempotency, retry/DLQ, health, observability)

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 3: Reliability and shared code, part 1 of 2 (`docs/project-plan.md`). Part 2 is `05-shared-code.md` |
| **Boundaries touched** | Catalog, Order, Payment, Basket (checkout publish order), `FStore.EventBus` (`BasketCheckoutEvent`), every service `Program.cs` (health, telemetry, migration flag), `docker-compose.yml`, `.env.example` |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `context/feature-specs/01-saga-update.md`, `05-shared-code.md` |

---

## 1. Problem

- **Events can be lost or duplicated.** Services save to the database and then publish to RabbitMQ as two separate steps. A crash between them leaves an order with no event (saga stuck). RabbitMQ redelivery can run a consumer twice.
- **Checkout is not idempotent.** A redelivered `BasketCheckoutEvent` can create two orders. Payment can record two payments for one order.
- **No retry policy or dead-letter handling.** A transient failure sends the message straight to `_error`.
- **No health checks.** Compose can't tell when a service is ready, so the gateway can start before its dependencies.
- **Hard to debug.** A checkout crosses five services with no shared trace or structured log.
- **Migrations run on every startup** with no way to turn that off.

## 2. Goal

- No lost and no duplicated saga events: transactional outbox on the SQL Server services, inbox deduplication on consumers.
- Checkout and payment are idempotent.
- Transient failures are retried with backoff, and poison messages end up in `_error` where they can be inspected.
- Every service exposes liveness and readiness, and Compose waits for healthy dependencies.
- One checkout can be followed end to end in traces and logs.
- Startup migrations are controlled by a config flag.

### Non-goals

- The shared messaging extension and the shared `ValidationBehavior`: `05-shared-code.md`.
- A real payment provider (the gateway stays a mock behind an interface).
- An outbox for Basket (it stays on Redis, see 4.1).
- A cleanup job for expired refresh tokens, and a separate migration job or container (a future change).
- CI and production compose: Phase 4.

### Prerequisites

- Phase 1 (saga) and Phase 2 (security) are done.
- Packages stay on MassTransit 8.x (`MassTransit.EntityFrameworkCore` 8.x) and MediatR 11.x (licensing).
- **Order of work with spec 05:** the outbox and retry settings are wired through `AddFStoreMessaging` (spec 05, unit U1). Do 05 U1 first, then the outbox units here.

## 3. Target Design

```mermaid
sequenceDiagram
    autonumber
    participant B as Basket (Redis)
    participant O as Order (SQL + outbox)
    participant C as Catalog (SQL + outbox)
    participant P as Payment (SQL + outbox)

    B->>O: BasketCheckoutEvent (CheckoutId)
    O->>O: one transaction: insert Order (unique CheckoutId) + outbox row
    O-->>C: OrderCreatedEvent (sent by the outbox after commit)
    C->>C: one transaction: inbox dedupe + reserve stock + outbox row
    C-->>O: StockReservedEvent
    O->>O: StockReserved + outbox OrderConfirmedEvent
    O-->>P: OrderConfirmedEvent
    P->>P: unique PaymentRecords.OrderId, skip if already processed
    P-->>O: PaymentProcessedEvent
```

## 4. Service Changes

### 4.1 Transactional outbox (Catalog, Order, Payment)

- Package `MassTransit.EntityFrameworkCore` 8.x. In each service call `AddEntityFrameworkOutbox<TDbContext>` for SQL Server with `UseBusOutbox()`, so application-side `Publish` calls are written to the outbox table in the same transaction as the business change.
- Add `UseEntityFrameworkOutbox<TDbContext>()` on the **receive endpoints** of the consumers, using that service's own DbContext. This gives:
  - inbox deduplication by `MessageId` (a redelivered message is skipped);
  - transactional publishing from consumers (events published in a consumer commit with the consumer's database changes).
- Outbox, inbox and outbox-state tables come from **new migrations** (one per service, in their own unit). Do not edit applied migrations.
- Delivery stays at-least-once. Consumers must still be written to be idempotent (see 4.2 and 4.3).
- **Basket (Redis, no outbox):** keep today's order. Publish `BasketCheckoutEvent` first, then delete the cart. If the delete fails after a publish, the user keeps a cart whose checkout is already in flight. Order's idempotency (4.2) makes a second checkout of the same `CheckoutId` harmless.

### 4.2 Idempotent checkout (Order)

- `BasketCheckoutEvent` gets a `CheckoutId` (`Guid`). The change is **additive** (`FStore.EventBus` rule): Basket generates it, and Order treats an empty value as a legacy message.
- `Order` gets `CheckoutId`, with a **unique index** on `Orders.CheckoutId` (migration).
- `BasketCheckoutConsumer`: if an order with this `CheckoutId` exists, log and return without creating another. A unique-index violation from a race is treated the same way (caught, not retried as an error).

### 4.3 Payment

- Extract `IPaymentGateway` (`Task<PaymentResult> ChargeAsync(...)`) with `MockPaymentGateway` implementing the **current rule** (decline above the existing limit). Register it in DI so a real provider can replace it later.
- Add a **unique index** on `PaymentRecords.OrderId` (migration). If a record already exists for the order, the consumer skips the charge and re-publishes nothing new (the outbox and inbox already protect the event).
- Keep `PaymentProcessedEvent` unchanged.

### 4.4 Retry and dead-letter

Behaviour (configured once in the shared bus setup, spec 05):

- Immediate retries with exponential backoff, for example 5 attempts from 200 ms up to 5 s.
- Then delayed redelivery for longer outages, for example 1 min, 5 min, 15 min (needs the RabbitMQ delayed-message mechanism, see Open Question 2).
- After the last attempt the message goes to the `<queue>_error` queue.
- **Do not retry** exceptions that can never succeed: validation and `NotFoundException`/`ConflictException`-style business failures go straight to `_error`.

### 4.5 Health checks (every service)

- `GET /health/live`: process is up, no dependency checks.
- `GET /health/ready`: dependency checks. SQL Server (Catalog, Order, Payment, Identity), Redis (Basket), RabbitMQ (all bus services).
- Both endpoints are anonymous and are **not** routed through the gateway.
- `docker-compose.yml`: add a `healthcheck` per service against `/health/ready`, and make the gateway `depends_on` each service with `condition: service_healthy`. Services `depends_on` their SQL, Redis and RabbitMQ containers the same way (add their healthchecks).

### 4.6 Observability

- **Logging:** Serilog structured logging in every service (console sink, JSON in non-Development), with `CorrelationId`/`TraceId` and `OrderId` where known.
- **Tracing:** OpenTelemetry with ASP.NET Core, `HttpClient`, EF Core and MassTransit instrumentation (`MassTransit` activity source), exported by OTLP. Trace context must flow through the message headers so one checkout is a single trace across the services.
- Export target is configuration (`OTEL_EXPORTER_OTLP_ENDPOINT`). Add an **optional** Seq or Jaeger container in compose (a compose profile, off by default). No exporter configured means no export, and the service still starts.
- Never log tokens, passwords or full payment data.

### 4.7 Migrations at startup

- Add typed options `Database:MigrateOnStartup` (bool, validated with `.Validate(...).ValidateOnStart()`), default `true` for now. When `false`, the service starts without calling `Migrate()`.
- Compose keeps the default. Production can turn it off once migrations are applied by another step.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | MassTransit EF outbox plus inbox (8.x) on Catalog, Order and Payment | Removes the save-then-publish gap and gives consumer deduplication without custom code |
| D2 | Basket keeps publish-then-delete, with Order idempotent on `CheckoutId` | Redis has no transaction with the bus. A rare duplicate publish is cheap to absorb |
| D3 | Unique indexes (`Orders.CheckoutId`, `PaymentRecords.OrderId`) are the final guard | Correct even if a message bypasses the inbox (for example after the inbox cleanup window) |
| D4 | Health, tracing and migration flag are separate units from the outbox | Different risk and rollback. Migrations go in their own unit |
| D5 | Delivery is at-least-once and consumers stay idempotent | Exactly-once is not available across SQL and RabbitMQ |

## 6. Open Questions

1. **Inbox/outbox cleanup.** The MassTransit cleanup service removes delivered rows after a retention period. Pick it (for example 7 days). *Needed before U1.*
2. **Delayed redelivery mechanism.** It needs the RabbitMQ delayed-message plugin, or the broker-independent scheduler. Is the plugin acceptable in the compose RabbitMQ image? If not, drop delayed redelivery and rely on immediate retries only. *Needed before U4.*
3. **Seq or Jaeger?** Which optional container goes into compose (or neither). *Needed before U6.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

Do `05-shared-code.md` U1 (`AddFStoreMessaging`) before U2 below.

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | `BasketCheckoutEvent.CheckoutId` (additive) and Basket sets it | Unit test: Basket checkout sets a non-empty `CheckoutId` |
| U2 | Order: outbox wiring and `UseEntityFrameworkOutbox` on its endpoints | Build and tests pass, events still flow in the harness |
| U3 | Order migration: outbox/inbox tables, `CheckoutId` column + unique index. `BasketCheckoutConsumer` idempotency | Unit test: the same event twice creates one order |
| U4 | Catalog: outbox wiring, endpoints, migration | Reserve and release tests still pass, a duplicate `OrderCreatedEvent` reserves stock once |
| U5 | Payment: `IPaymentGateway`, outbox wiring, unique `OrderId` index, migration | Unit test: the same order twice records one payment |
| U6 | Retry and dead-letter policy in the shared bus config | Test harness: a failing consumer is retried, then faulted to `_error` |
| U7 | Health endpoints on every service, compose healthchecks and `depends_on: service_healthy` | `docker compose ps` shows all healthy |
| U8 | Serilog and OpenTelemetry in every service, optional Seq/Jaeger profile | One checkout is one trace across the services |
| U9 | `Database:MigrateOnStartup` flag in every service | Unit test for the options, manual start with the flag off |
| U10 | Verification (section 9) and docs sync (section 10). Commit | All scenarios pass |

Migrations (U3, U4, U5) are separate units from the code changes around them.

## 8. Tests

**Unit**
- `BasketCheckoutConsumer`: duplicate `CheckoutId` creates one order. A unique-index race is swallowed, not retried.
- Payment consumer: duplicate `OrderId` records one payment. `MockPaymentGateway` keeps the current approve/decline rule.
- Options validation for `Database:MigrateOnStartup`.

**Integration (MassTransit test harness, in-memory)**
- A consumer that throws a transient error is retried and then succeeds.
- A consumer that always throws ends in the `_error` queue after the configured attempts.
- A message delivered twice with the same `MessageId` runs the consumer once (inbox).
- Full saga with the outbox: checkout to `Paid`, and payment declined to `Cancelled`, with no duplicate events.

## 9. Verification (end to end)

Prerequisites: a fresh `.env`, `docker compose up -d --build`, every container healthy. Gateway on `5000`.

1. **Health:** `/health/live` and `/health/ready` return 200 on every service. Stop RabbitMQ → `/health/ready` fails, `/health/live` still passes. `docker compose ps` shows healthy.
2. **Startup order:** `docker compose up` from cold, the gateway only starts after the services are healthy.
3. **Outbox:** stop RabbitMQ, place an order, the order is saved and `OutboxMessage` has a row. Start RabbitMQ → the event is delivered and the saga completes.
4. **Idempotency:** replay the same `BasketCheckoutEvent` from the RabbitMQ UI (15672) → still one order. Replay `OrderConfirmedEvent` → still one payment.
5. **Retry and DLQ:** force a consumer failure → the message is retried, then lands in the `_error` queue. Nothing is left in `_error` after a normal checkout.
6. **Tracing:** one checkout shows as a single trace across Basket, Order, Catalog and Payment.
7. **Migration flag:** with `Database:MigrateOnStartup=false` the service starts and does not migrate.

## 10. Docs to update when done

- `context/architecture.md`: outbox/inbox tables, `CheckoutId`, health endpoints, the retry and DLQ policy, tracing, and the migration flag.
- `context/progress-tracker.md`: move these units to Completed, record D1–D5, close or carry over the Open Questions.
- `.env.example`: `Database__MigrateOnStartup`, OTLP endpoint, and any optional Seq/Jaeger variables.
- `CLAUDE.md`: mention the outbox rule only if it changes the saga guidance.

## 11. Definition of Done

- [ ] Units U1–U10 complete, and every test in section 8 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
- [ ] Every scenario in section 9 passes.
- [ ] No applied migration was edited, and each new migration is its own unit.
- [ ] No invariant in `architecture.md` is broken (all consumers idempotent, event changes additive).
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1–3 are answered, and the answers are recorded in `progress-tracker.md`.
