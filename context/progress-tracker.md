# Progress Tracker

Update this file after every meaningful implementation
change.

## Current Phase

- Phase 1 (checkout works end to end) in progress. The checkout saga (feature spec 01, units U1–U8) is implemented and verified. Still open in Phase 1: the JWT config and gateway route-policy work (a separate spec). Not committed yet.

## Current Goal

- Get the checkout saga working end to end, so an order goes from basket to `Paid`, or to `Cancelled` with compensation (see `docs/project-plan.md` → Phase 1).

## Completed

- Full project review, with findings recorded in `docs/project-plan.md` → Key review findings.
- Production-readiness plan approved and saved to `docs/project-plan.md`.
- Context files filled in from the plan (`context/*.md`).
- **Feature spec 01, checkout saga (U1–U8), implemented 2026-12-09:**
  - U1: consumers are registered from the `*.Application` assemblies in Basket, Payment, Catalog and Order. Compose `ConnectionStrings__BasketDb` / `__RabbitMq` typo fixed, and payment-api exposes `5005`.
  - U2: Payment `InitialPayment` migration (with `decimal(18,2)` on `Amount`) and an idempotent `OrderConfirmedConsumer`.
  - U3: `StockReservedEvent` added, `OrderCancelledEvent.Items` added (`OrderCancelledItem`), file renamed to `OrderCancelledEvent.cs`.
  - U4: Order domain has `StockReserved = 5` / `Paid = 6`, `MarkAsStockReserved` / `MarkAsPaid`, `MarkAsConfirmed` removed, `MarkAsShipped` accepts `Paid` or legacy `Confirmed`, `_items` is private and `UserId` is a property.
  - U5: Order `StockReservedConsumer` (new), guarded `StockReservationFailedConsumer` and `PaymentProcessedConsumer`, idempotent `CancelOrderCommandHandler` that publishes items.
  - U6: Basket `OrderCancelledConsumer` plus `IBasketRepository.TryMarkRestoredAsync` (`basket:restored:{orderId}`, `SET NX EX 7d`).
  - U7: Catalog `Product.ReserveStock/ReleaseStock`, `RowVersion`, `StockReservation` entity and table, migration `AddStockReservation`, `OrderCreatedConsumer` / `OrderCancelledConsumer`, and a retry `ConsumerDefinition` for each.
  - U8: end-to-end run on Docker (service ports called directly) passed for all six scenarios in spec section 10. Docs synced (`architecture.md`, `README.md`; `ui-context.md` already had the badge mapping).
  - Tests added: Order domain/consumer/handler unit tests and a status round-trip integration test, Basket and Catalog consumer unit tests, Catalog domain and parallel-reservation integration tests, and a new `FStore.Payment.UnitTests` project (added to `FStore.slnx`). Everything passes under `dotnet test FStore.slnx`.
- **Things found and fixed beyond the written spec** (needed for the saga to work):
  - Catalog and Basket both consume `OrderCancelledEvent` and shared one `OrderCancelled` queue, so they would have competed for each message. Every service now sets `KebabCaseEndpointNameFormatter("<service>", false)`, giving queues like `catalog-order-cancelled`, `basket-order-cancelled`, `order-stock-reserved`, `payment-order-confirmed`. Old PascalCase queues on an existing broker are orphans and should be deleted.
  - Catalog never ran `MigrateAsync()` at startup (the other services do), so a fresh Docker run had no Catalog schema and the new migration would never apply. Added it to `FStore.Catalog.Api/Program.cs`.

## In Progress

- Feature spec 01 (checkout saga update), units U1–U8 in order. Status per unit is recorded under Completed as each one finishes.
- Spec assumptions used while implementing (open questions not yet answered by the user): `Paid` is the new success status (Q1), user cancel of a paid order keeps today's behaviour with no refund (Q2 option c), the cart is restored on every cancel including user-initiated (Q3 / D4).

## Next Up

Phase 1 units 2–7 below are done (see Completed: spec `context/feature-specs/01-saga-update.md`, which also fixed the compose `__` typo from unit 1).
Remaining in Phase 1: the JWT config and gateway parts of units 1 and 8, which need a separate spec, then the Phase 1 commit.

Phase 1 units, in order (2–7 done):

1. Fix the config so every service starts: the shared `Jwt:*` section (gateway, Identity `JwtOptions`, Catalog, compose, CI), the compose `ConnectionStrings__BasketDb` / `__RabbitMq` typo, and a valid Base64 dev key in Identity.
2. Fix consumer registration (`AddConsumers` from the Application assembly) in Basket, Payment and Catalog.
3. Payment initial EF migration.
4. Event contracts: add `StockReservedEvent`, add `Items` to `OrderCancelledEvent`, rename `OrderCancelEvent.cs` to `OrderCancelledEvent.cs`.
5. Catalog: `Product.ReserveStock/ReleaseStock`, a `rowversion` with a migration, `OrderCreatedConsumer`, `OrderCancelledConsumer`.
6. Order: the `StockReserved`/`Paid` statuses, `StockReservedConsumer`, idempotent `PaymentProcessedConsumer`, items on the cancel event.
7. Basket: `OrderCancelledConsumer` (restore the cart).
8. Gateway route policies: split the catalog route into read (anonymous) and write (`AdminOnly`). Basket and order use `Authenticated`.

Later phases: Phase 2 Security, Phase 3 Reliability and shared code, Phase 4 CI, tests, frontend and docs (see `docs/project-plan.md`).

## Open Questions

- **Implemented on assumption, awaiting the user's confirmation** (spec 01, section 7):
  - Cart restore: **merge**, summing quantities, on every cancellation including a user cancel (D4; spec Q3 asks whether user cancels should restore the cart).
  - Cancelling an order that's already `Paid`: today's behaviour kept (allowed before `Shipped`, stock released, **no refund**, a Warning is logged if a payment lands on a cancelled order). Spec Q2 options: (a) block, (b) add a `RefundRequestedEvent`, (c) keep. Implemented (c).
  - Success status named `Paid`, with `Confirmed` kept as legacy (spec Q1).
- `OrderDto` doesn't expose `CancellationReason`, so the reason is only visible in the database. Consider adding it when the frontend badges are done (Phase 4).
- Which production domain and API base URL? Needed for CORS origins, the cookie domain and the frontend `VITE_API_BASE_URL` / runtime config.
- Purge leaked secrets from git history with git-filter-repo? (The user decides. Rotating them is required either way.)

## Architecture Decisions

Saga spec decisions (D1–D6, `context/feature-specs/01-saga-update.md` §6):

- **D1** `OrderConfirmedEvent` stays as the "stock reserved, ready to charge" signal (no rename).
- **D2** Add `StockReserved = 5` and `Paid = 6`; keep `Confirmed = 1` as a legacy status (treated as Paid, still shippable). Enum ints are never renumbered.
- **D3** Catalog stores `StockReservation` rows so it releases exactly what was reserved and both consumers are idempotent.
- **D4** Restore the cart on every `OrderCancelledEvent`, merging quantities.
- **D5** `OrderCancelledEvent` carries item name and price so Basket restores without calling Catalog.
- **D6** Idempotency by state checks until the Phase 3 outbox/inbox.

- **The app is for production**, deployed with Docker Compose on a VPS. So: no secrets in git, health checks, observability, and a production compose file.
- **Catalog reserves stock** (no separate Inventory service). Catalog already owns `StockQuantity`, which keeps the service count low.
- **Choreography saga** stays (no orchestrator). This matches the existing design and the README's reasoning.
- **Auth is enforced at the gateway and in each service.** Defence in depth: services can be reached without the gateway inside the Docker network.
- **The user identity comes from the JWT `sub` claim** in Basket and Order. This fixes the IDOR where any caller could act on any userId.
- **Server-side pricing:** Basket fetches the price, name and stock from Catalog, so client-supplied prices can't be tampered with.
- **Refresh token in an httpOnly cookie, access token in memory.** This removes the XSS token theft that localStorage allowed, and fixes being logged out every 15 minutes.
- **Payment stays a mock behind `IPaymentGateway`.** A real provider can be added later without saga changes.
- **Transactional outbox and inbox through MassTransit EF (8.x).** This prevents lost or duplicated events. Basket (Redis) instead relies on an idempotent `CheckoutId` on the Order side.
- **Pin MassTransit 8.x and MediatR 11.x**, because later majors are commercially licensed.
- **One JWT config section `Jwt:{Issuer,Audience,SigningKeyBase64,AccessTokenMinutes}`** in every service. This ends the `Jwt` vs `JwtSettings` drift.
- **Delivery is phased, one commit per phase**, with build and tests green before moving on.

## Session Notes

- Uncommitted changes in `src/Gateways/FStore.ApiGateway/{Program.cs,appsettings.json}` (the `Jwt` section plus route policies) are **incomplete**: the gateway won't start, and the catalog requires auth. Finish them in Phase 1, unit 1 (don't discard them blindly).
- **The user must do this manually:** change the JWT signing key and the SQL `sa` password. The old values are in git history (commits such as "Add key").
- `src/Apps/FStore.Web/src/index.css` still holds leftover Vite starter styles (`#root` fixed width, centred text, `.hero`). Clean it up in Phase 4.
- CI currently runs no Payment or gateway tests. Phase 4 adds them. (`FStore.Payment.UnitTests` now exists and is in `FStore.slnx`, but check `.github/workflows/ci.yml` picks it up.)
- `docker-compose.yml` gives `catalog-api` no `JwtSettings__*`, so Catalog fails fast in a plain `docker compose up`. The saga verification used a throwaway compose override that adds it. This belongs to the separate JWT/config spec.
- `CatalogApiFactory` (Catalog integration tests) ignores the table `_EFMigrationsHistory` in Respawn, but the real name is `__EFMigrationsHistory`, so migration history is wiped between tests. Harmless today; fix it with the Phase 4 test work.
- Docker Desktop on this machine sometimes fails to forward host port `5004` (Identity) while the container is healthy. It's an environment glitch, not a code issue.
