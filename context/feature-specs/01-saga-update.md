# Feature Spec 01: Checkout Saga Update

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 1: Checkout works end to end (`docs/project-plan.md`) |
| **Boundaries touched** | `FStore.EventBus`, Catalog, Order, Payment, Basket, `docker-compose.yml` |
| **Related context** | `context/architecture.md` (Invariants 1, 4, 5, 6, 9), `context/code-standards.md` |

---

## 1. Problem

The checkout saga described in the README can't complete today:

- No service publishes `OrderConfirmedEvent`. Order publishes `OrderCreatedEvent`, but nothing consumes it, so
  Payment never runs and **every order stays `Pending` forever**.
- Basket and Payment register consumers with `x.AddConsumers(typeof(Program).Assembly)`. That's the Api assembly,
  but the consumers live in `*.Application/Consumers`. So `OrderConfirmedConsumer`, `ProductPriceChangedConsumer`
  and `ProductDeletedConsumer` are **never registered**.
- Payment has **no EF migrations**, so `MigrateAsync()` creates no tables and the first payment insert fails.
- No stock logic exists. `Product.StockQuantity` is never decremented.
- Nothing consumes `OrderCancelledEvent`, so the compensations the README promises (release stock, restore the
  cart) don't exist.
- `docker-compose.yml` passes `ConnectionStrings_BasketDb` / `ConnectionStrings_RabbitMq` with **one** underscore,
  so Basket in Docker ignores them and tries `localhost:6379`.

## 2. Goal

A checkout moves through a choreography saga to a final state, with correct compensation:

- **Happy path:** an order reaches `Paid`, and Catalog stock is decremented by exactly the ordered quantities.
- **Stock failure:** the order ends `Cancelled`, no stock changes, and the cart is restored.
- **Payment declined:** the order ends `Cancelled`, the reserved stock is released, and the cart is restored.
- Every consumer is safe to redeliver (idempotent by state), since the outbox only arrives in Phase 3.

### Non-goals (later phases or specs)

- Auth on Basket and Order, user ID from the token, server-side pricing: Phase 2.
- Transactional outbox/inbox, shared MassTransit setup, retry/DLQ policy across all services, `IPaymentGateway`: Phase 3.
- The MassTransit test-harness saga test, and frontend status badges for the new statuses: Phase 4.
- Gateway `Jwt` config and route-policy fixes: a separate spec. This spec is verified by calling the service ports directly.
- Refunds for paid orders that are later cancelled (see Open Questions).

## 3. Target Flow

```mermaid
sequenceDiagram
    autonumber
    participant B as Basket
    participant O as Order
    participant C as Catalog
    participant P as Payment

    B->>O: BasketCheckoutEvent
    O->>O: Create order (Pending)
    O->>C: OrderCreatedEvent
    alt all items in stock
        C->>C: Reserve stock (all or nothing)
        C->>O: StockReservedEvent
        O->>O: Pending → StockReserved
        O->>P: OrderConfirmedEvent
        P->>P: Charge (mock: decline if > $10,000)
        P->>O: PaymentProcessedEvent
        alt payment succeeded
            O->>O: StockReserved → Paid
        else payment declined
            O->>O: StockReserved → Cancelled
            O-->>C: OrderCancelledEvent (release stock)
            O-->>B: OrderCancelledEvent (restore cart)
        end
    else stock insufficient
        C->>O: StockReservationFailedEvent
        O->>O: Pending → Cancelled
        O-->>C: OrderCancelledEvent (no-op: nothing reserved)
        O-->>B: OrderCancelledEvent (restore cart)
    end
```

### Order status lifecycle

`OrderStatus` is stored as an **int** (`HasConversion<int>()`). Existing values must not be renumbered.
New values are appended:

```csharp
public enum OrderStatus
{
  Pending = 0,
  Confirmed = 1,      // legacy: no longer set by the saga; treated as Paid (existing rows)
  Cancelled = 2,
  Shipped = 3,
  Delivered = 4,
  StockReserved = 5,  // new
  Paid = 6            // new
}
```

| From | Event / action | To | Domain method |
| --- | --- | --- | --- |
| `Pending` | `StockReservedEvent` | `StockReserved` | `MarkAsStockReserved()` |
| `StockReserved` | `PaymentProcessedEvent` (success) | `Paid` | `MarkAsPaid()` |
| `Pending` | `StockReservationFailedEvent` | `Cancelled` | `MarkAsCancelled(reason)` |
| `StockReserved` | `PaymentProcessedEvent` (failure) | `Cancelled` | `MarkAsCancelled(reason)` |
| `Pending` / `StockReserved` / `Paid` | User `DELETE /api/orders/{id}` | `Cancelled` | `MarkAsCancelled(reason)` (unchanged rule: not after `Shipped`) |
| `Paid` or legacy `Confirmed` | Admin ships | `Shipped` | `MarkAsShipped()` (accepts both) |
| `Shipped` | Admin delivers | `Delivered` | `MarkAsDelivered()` |

`MarkAsConfirmed()` is **removed**. Its callers and tests move to `MarkAsPaid()`.

## 4. Event Contracts (`src/BuildingBlocks/FStore.EventBus/Events/`)

Changes are additive, except the planned file rename.

| Event | Change | Shape |
| --- | --- | --- |
| `BasketCheckoutEvent` | unchanged | `UserId, ShippingAddress, Notes, Items[ProductId, ProductName, UnitPrice, Quantity]` |
| `OrderCreatedEvent` | unchanged | `OrderId, UserId, TotalAmount, Items[ProductId, Quantity]` |
| `StockReservedEvent` | **new** | `OrderId` |
| `StockReservationFailedEvent` | unchanged | `OrderId, Reason` |
| `OrderConfirmedEvent` | unchanged; now actually published | `OrderId, UserId, TotalAmount` (means "stock reserved, ready to charge") |
| `PaymentProcessedEvent` | unchanged | `OrderId, IsSuccessful, FailureReason` |
| `OrderCancelledEvent` | **add `Items`**; rename the file `OrderCancelEvent.cs` → `OrderCancelledEvent.cs` | `OrderId, UserId, Reason, Items[ProductId, ProductName, UnitPrice, Quantity]` |

New item record: `OrderCancelledItem { ProductId, ProductName, UnitPrice, Quantity }`.
It carries the name and price so Basket can restore the cart without calling Catalog.
(Phase 2 re-prices carts from Catalog anyway.)

## 5. Service Changes

### 5.1 Catalog: owns stock reservation

**Domain (`FStore.Catalog.Domain`)**
- `Product.ReserveStock(int quantity)`: throws if `quantity <= 0`. Returns `false` and makes no change if `StockQuantity < quantity`. Otherwise it decrements.
- `Product.ReleaseStock(int quantity)`: throws if `quantity <= 0`, and increments.
- New entity `StockReservation { Id, OrderId, ProductId, Quantity, Status (Reserved | Released), CreatedAt, ReleasedAt? }`.
  It records exactly what was reserved for each order. That makes release correct (Invariant 5) and makes both consumers idempotent.

**Infrastructure (`FStore.Catalog.Infrastructure`)**
- `Product`: add a `byte[] RowVersion` mapped with `.IsRowVersion()` (optimistic concurrency on stock).
- `StockReservations` table with a unique index on `(OrderId, ProductId)` and an index on `OrderId`.
- One migration: `AddStockReservation` (rowversion and the new table).

**Application (`FStore.Catalog.Application/Consumers/`)**
- `OrderCreatedConsumer` (`OrderCreatedEvent`):
  1. If `StockReservations` already has rows for this `OrderId`, it was already processed: re-publish `StockReservedEvent` and return.
  2. Load every product in `Items` in one query. Treat a missing product as insufficient stock.
  3. Call `ReserveStock` on each product. If any returns `false`, change nothing, publish
     `StockReservationFailedEvent { Reason = "Insufficient stock for <names>" }` and return.
  4. Otherwise add `StockReservation` rows (`Reserved`), `SaveChangesAsync`, and publish `StockReservedEvent`.
  - Saving once makes it atomic: all or nothing. A `DbUpdateConcurrencyException` propagates and is retried (see 5.6).
- `OrderCancelledConsumer` (`OrderCancelledEvent`):
  - Load the reservations for `OrderId` with `Status == Reserved`. If there are none, return (no-op: a stock failure, or already released).
  - Call `ReleaseStock` on each product, mark the reservations `Released`, and save once.
- `ReserveStock`/`ReleaseStock` are the only code paths that change stock from events. Admin product edits keep setting `StockQuantity` directly (unchanged).

### 5.2 Order: drives the status lifecycle

**Domain**: add `MarkAsStockReserved()` and `MarkAsPaid()`, remove `MarkAsConfirmed()`, and make `MarkAsShipped()` accept `Paid` or `Confirmed` (section 3).
Make the public `_items` field `private` and `UserId` a property, as `code-standards.md` requires. Make sure the EF mapping still works through the backing field.

**Consumers (`FStore.Order.Application/Consumers/`)**
- `BasketCheckoutConsumer`: unchanged in this spec. (Idempotency by `CheckoutId` comes in Phase 3.)
- `StockReservedConsumer` (**new**):
  - load the order with its items. If it's missing, log a warning and return;
  - `Pending`: `MarkAsStockReserved()`, save, and publish `OrderConfirmedEvent { OrderId, UserId, TotalAmount }`;
  - `StockReserved` (redelivery): re-publish `OrderConfirmedEvent` and return. Payment is idempotent;
  - any other status (e.g. `Cancelled` by the user meanwhile): log and return. The user's cancel already triggered the stock release.
- `StockReservationFailedConsumer`: only acts if the status is `Pending`. Otherwise log and return.
- `PaymentProcessedConsumer`:
  - load the order **with its items** (needed for the cancel event);
  - success, status `StockReserved`: `MarkAsPaid()` and save;
  - failure, status `StockReserved`: send `CancelOrderCommand(orderId, reason)`;
  - status already `Paid` or `Cancelled` (redelivery): log and return without throwing;
  - a success arriving for an order the user has already `Cancelled`: log at **Warning** ("payment captured for cancelled order"). Refunds are out of scope (Open Question 2).
- Registration: replace the three explicit `AddConsumer<...>` calls with `x.AddConsumers(typeof(FStore.Order.Application.DependencyInjection).Assembly)`.

**Commands**
- `CancelOrderCommandHandler`:
  - an order that's already `Cancelled` returns `true` without throwing (idempotent);
  - publish `OrderCancelledEvent` with `Items` mapped from the order items.
- `CreateOrderCommandHandler`: remove the stale "Inventory service doesn't exist yet" comment. Behaviour unchanged.

### 5.3 Payment

- Fix registration: `x.AddConsumers(typeof(FStore.Payment.Application.DependencyInjection).Assembly)`.
- Add the initial migration `InitialPayment` under `FStore.Payment.Infrastructure/Migrations`. Add `Microsoft.EntityFrameworkCore.Design` to the startup project if it's missing.
- `OrderConfirmedConsumer`: if a `PaymentRecord` already exists for `OrderId`, re-publish `PaymentProcessedEvent` from the stored record and return, so the customer is never charged twice. (The unique index on `OrderId` and `IPaymentGateway` come in Phase 3.)
- The mock rule is unchanged: decline when `TotalAmount > 10,000`.

### 5.4 Basket

- Fix registration: `x.AddConsumers(typeof(FStore.Basket.Application.DependencyInjection).Assembly)`. This also brings the existing price and delete consumers to life.
- `OrderCancelledConsumer` (**new**) restores the cart:
  - **Idempotency guard:** `SET basket:restored:{OrderId} 1 NX EX 604800` (7 days). If the key already exists, return.
  - Load the current cart for `UserId`, or create an empty one.
  - **Merge** the `Items`: when a `ProductId` is already in the cart, add the quantities and keep the cart's price and name. Otherwise add the item with the event's name and price.
  - `SaveBasketAsync` (refreshes the TTL and the `product:{id}:users` index).
  - Add `IBasketRepository.TryMarkRestoredAsync(Guid orderId)` for the guard, so `IDatabase` stays inside Infrastructure.

### 5.5 Docker Compose

- basket-api: `ConnectionStrings_BasketDb` → `ConnectionStrings__BasketDb`, and `ConnectionStrings_RabbitMq` → `ConnectionStrings__RabbitMq`.
- payment-api: add the `ports: "5005:8080"` mapping so it can be checked during verification (optional; internal only in prod compose later).

### 5.6 Retry (minimal, until Phase 3)

The Catalog consumers need a retry so the optimistic-concurrency conflicts from 5.1 resolve themselves.
Add a `ConsumerDefinition` for `OrderCreatedConsumer` and `OrderCancelledConsumer` with
`UseMessageRetry(r => r.Intervals(100, 500, 1000, 2000))`, handling `DbUpdateConcurrencyException`.
A message that still fails goes to `_error` (default MassTransit behaviour). Phase 3 replaces this with the shared policy.

## 6. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Keep `OrderConfirmedEvent` as the "ready to charge" signal and don't rename it | Payment already consumes it. A rename would mean a contract change across services for no behaviour gain. |
| D2 | Add `StockReserved = 5` and `Paid = 6`, and keep `Confirmed = 1` as legacy | The int-stored enum must not be renumbered. Existing `Confirmed` rows stay valid and shippable. |
| D3 | Catalog records `StockReservation` rows | It's the only reliable way to release exactly what was reserved, and to make both Catalog consumers idempotent before the Phase 3 outbox. |
| D4 | Restore the cart on **every** `OrderCancelledEvent` (system or user), **merging** quantities | One rule, no extra event field. Merging never loses items the user added in the meantime. |
| D5 | `OrderCancelledEvent` carries the item name and price | Basket can restore the cart without a synchronous call to Catalog. Phase 2 re-prices from Catalog anyway. |
| D6 | Idempotency by state checks in Phase 1 | The outbox/inbox only arrives in Phase 3, and redelivery must already be safe (Invariant 4). |

## 7. Open Questions (resolve before the unit that needs them)

1. **`Paid` vs `Confirmed`** (D2): this spec uses `Paid` for the new success state, as the plan says. If you'd rather reuse `Confirmed`, drop `Paid`, and the new transition becomes `StockReserved → Confirmed`. *Needed before unit U4.*
2. **Cancelling a paid order:** today a user may cancel until `Shipped`, and the stock is released, but **no refund event exists**. Options:
   - (a) block user cancellation once the order is `Paid`;
   - (b) allow it and add a `RefundRequestedEvent` to Payment (new scope);
   - (c) keep today's behaviour and log it.
   *This spec assumes (c). Confirm or choose.*
3. **Cart restore after a user-initiated cancel** (D4): is restoring the cart wanted when the *user* cancels, or only when the system cancels (stock or payment)? *Needed before unit U6.*

## 8. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Consumer registration fix (Basket, Payment, Order, Catalog) + compose `__` fix | Build. `docker compose up`: RabbitMQ shows queues for `order-confirmed`, `product-price-changed` and `product-deleted` |
| U2 | Payment `InitialPayment` migration + idempotent `OrderConfirmedConsumer` | Build + test. The `PaymentRecords` table exists after startup |
| U3 | Event contracts: `StockReservedEvent`, `OrderCancelledEvent.Items`, file rename | Build the whole solution, and fix the compile errors in Order and its tests |
| U4 | Order domain: new statuses and methods, `MarkAsConfirmed` removed, encapsulation; update `OrderTests` | `FStore.Order.UnitTests` green |
| U5 | Order consumers and commands: `StockReservedConsumer`, guarded `StockReservationFailedConsumer` and `PaymentProcessedConsumer`, cancel event with items, idempotent cancel | Order unit + integration tests green |
| U6 | Basket `OrderCancelledConsumer` + `TryMarkRestoredAsync` | Basket unit tests green |
| U7 | Catalog: `ReserveStock`/`ReleaseStock`, `StockReservation`, rowversion, migration, both consumers, retry definition | Catalog unit + integration tests green |
| U8 | End-to-end verification (section 10) + docs sync (section 11) | All scenarios pass. Commit Phase 1 saga work |

U3 changes the contract together with its direct consumers' compile fixes. That's the one allowed cross-boundary step.

## 9. Tests

**Unit**
- `Product.ReserveStock`: enough stock decrements; too little returns `false` and leaves the stock unchanged; quantity ≤ 0 throws. `ReleaseStock` increments.
- `OrderEntity`:
  - each allowed transition in section 3 succeeds, and every disallowed one throws;
  - `MarkAsShipped` accepts both `Paid` and `Confirmed`;
  - rewrite the existing `MarkAsConfirmed*` tests for `MarkAsPaid`.
- Catalog `OrderCreatedConsumer`:
  - all in stock: stock decremented, reservations written, `StockReservedEvent` published;
  - one item short: nothing changes, `StockReservationFailedEvent` published;
  - redelivery: no double decrement, the event is re-published.
- Catalog `OrderCancelledConsumer`: releases the reserved quantities and marks them `Released`; a second delivery is a no-op; an order with no reservations is a no-op.
- Order consumers:
  - `StockReservedConsumer` from `Pending` publishes `OrderConfirmedEvent` with the right total, and ignores `Cancelled`;
  - `PaymentProcessedConsumer` success → `Paid`, failure → `Cancelled` plus the event with items, and a duplicate is a no-op.
- `CancelOrderCommandHandler`: publishes `Items`. An order that's already cancelled returns `true` without publishing again.
- Payment `OrderConfirmedConsumer`: a second delivery creates no second record and re-publishes the same result.
- Basket `OrderCancelledConsumer`: restores into an empty cart; merges quantities into an existing cart; a second delivery is a no-op.

**Integration** (existing Testcontainers fixtures)
- Order: the stored `Status` int values for `StockReserved` (5) and `Paid` (6) round-trip.
- Catalog: the `StockReservation` migration applies, and two parallel reservations of the last unit end with exactly one success (a rowversion conflict, then a retry).

## 10. Verification (end to end, Docker)

Prerequisites:
- `.env` is filled in, then `docker compose up -d --build`, and every container is healthy.
- These checks call the service ports directly (Basket `5002`, Order `5003`, Catalog `5001`), because the gateway fixes are a separate spec.
- Use the admin token (Identity `5004`) to create a test product with `StockQuantity = 5` and price `$100`.

1. **Happy path:**
   - Put 2 of the product in the basket of user U, then `POST /api/basket/checkout`;
   - within a few seconds `GET /api/orders/user/{U}` shows the order as `Paid`;
   - the product's `stockQuantity` is **3**;
   - the basket is empty;
   - one `PaymentRecords` row with `Status = Success`.
2. **Payment declined:**
   - Raise the product price to `$6,000` (the Basket price-change consumer now updates the cart), put 2 in the basket and check out;
   - the order is `Cancelled`, with `CancellationReason` containing "declined";
   - the stock is back to its value before checkout;
   - the basket holds the 2 items again.
3. **Stock failure:**
   - Check out a quantity of 10 when the stock is 3;
   - the order is `Cancelled`, with a reason that mentions insufficient stock;
   - the stock is unchanged;
   - the basket is restored;
   - no `PaymentRecords` row for the order.
4. **User cancel after reservation:** cancel a `StockReserved` or `Paid` order with `DELETE /api/orders/{id}`. The stock is released exactly once, and the cart is restored (per Open Question 3).
5. **Redelivery:** from the RabbitMQ UI, re-publish one `OrderCreatedEvent` and one `PaymentProcessedEvent` that were already handled. Stock, payment records and status don't change.
6. RabbitMQ UI (`15672`): every `_error` queue is empty, and no consumer queue holds stuck messages.

## 11. Docs to update when done

- `context/architecture.md`: confirm the status lifecycle (Invariant 6) and add the `StockReservations` table and the `basket:restored:{orderId}` key to the Storage Model.
- `context/progress-tracker.md`: move the Phase 1 saga units to Completed, record D1–D6, and close or carry over the Open Questions.
- `context/ui-context.md`: badge mapping for the `StockReserved`/`Paid` statuses (the frontend change itself comes in Phase 4).
- `README.md`: rewrite "The Event-Driven Checkout Flow" to match section 3. Catalog reserves stock, and there's no "Order reserves stock internally" step.

## 12. Definition of Done

- [ ] Units U1–U8 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
- [ ] Every scenario in section 10 passes, and no `_error` queue holds messages.
- [ ] No invariant in `architecture.md` is broken (especially 1, 4, 5, 6 and 9).
- [ ] The docs in section 11 are updated.
- [ ] Open Questions 1–3 are answered, and the answers are recorded in `progress-tracker.md`.
