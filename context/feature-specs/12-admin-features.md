# Feature Spec 12: Admin Order Management and Order Emails

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 7: Storefront and admin features, part 2 of 2 (`docs/project-plan.md`, items 1 and 5). Part 1 is `11-storefront.md`. Item 6 (real payment provider) stays out of scope |
| **Boundaries touched** | One unit per boundary: Order domain and application (U1), Order API (U2), event contracts in `FStore.EventBus` (U3), the email consumer and sender (U4), gateway config only if a route needs it (U5), frontend (U6 to U7), docs and verification (U8). EF migration only if Q3 is answered "persist timestamps", and then in its own unit |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `context/ui-context.md`, `context/backlog.md`, `01-saga-update.md`, `02-security-update.md`, `04-reliability.md` |

---

## 1. Problem

1. **Orders cannot leave `Paid`.** `OrderEntity.MarkAsShipped()` and `MarkAsDelivered()` exist in the domain, but no command, endpoint or page calls them. An admin has no way to see all orders or to fulfil one. `OrdersController` offers only `GET {id}`, `GET mine` and `DELETE {id}` (cancel).
2. **Domain guard failures become 500s.** The two methods throw `InvalidOperationException` on a bad transition, and `ExceptionMiddleware` maps unknown exceptions to a generic 500. A double-click on "Ship" must be a 409.
3. **Cancellation reason is hidden.** `OrderEntity.CancellationReason` is stored but `OrderDto` does not carry it, so a customer sees `Cancelled` with no reason (for example "payment declined").
4. **Customers get no email.** Nothing tells the customer that the order was paid, shipped or cancelled. The saga events that would drive it already exist.

## 2. Goal

- An admin can list all orders (filter by status, page), open one, ship a `Paid` order and mark a `Shipped` order delivered, from an admin orders page.
- Invalid transitions return 409 with a clear message, and a repeat of an already applied transition is safe.
- The customer sees the new status and, for a cancelled order, the reason.
- The customer receives an email when the order is paid, shipped, delivered or cancelled, sent behind an `IEmailSender` interface. Delivery failures never break the saga.

### Non-goals

- A real payment provider, refunds for cancelling a paid order, partial shipments, tracking numbers, returns (backlog).
- Admin cancel of someone else's order. The existing cancel stays owner or admin as in spec 02.
- Marketing emails, templates editor, unsubscribe pages. These are transactional messages only.
- A new microservice for notifications unless Q4 says so. Default: a consumer inside an existing service.
- Storefront changes (`11-storefront.md`).

### Prerequisites

- Phases 1 to 6 are done. `OrderCancelledEvent` carries the reason (spec 01). Email address lookup needs Q4 settled before U3.

## 3. Target Design

```text
GET   /api/orders                     AdminOnly   ?status=&page=&pageSize=   -> PagedResult<OrderSummaryDto>
GET   /api/orders/{id}                owner or admin (unchanged)            -> OrderDto + CancellationReason, UpdatedAt
POST  /api/orders/{id}/ship           AdminOnly   Paid -> Shipped           -> 200 OrderDto | 404 | 409
POST  /api/orders/{id}/deliver        AdminOnly   Shipped -> Delivered      -> 200 OrderDto | 404 | 409

Order domain      MarkAsShipped / MarkAsDelivered  ->  OrderShippedEvent, OrderDeliveredEvent (via outbox)
Notifications     consumes OrderConfirmed/Paid, Shipped, Delivered, Cancelled -> IEmailSender (SMTP, or log-only in dev)
Frontend          /admin/orders (list + filter)   /admin/orders/:id (detail + action buttons)
```

## 4. Changes (units are in section 7)

### 4.1 Order domain and application

- Add `ShipOrderCommand(Guid OrderId)` and `DeliverOrderCommand(Guid OrderId)` with handlers in `Features/Orders/Commands/`, and `GetOrdersQuery(Status?, PageNumber, PageSize)` in `Queries/`.
- Handlers load the order, call the domain method and save. A missing order throws `NotFoundException`. The domain methods keep their rules, and the handler turns `InvalidOperationException` into `ConflictException` (409) with the current status in the message. Prefer changing the domain to throw a domain-specific exception that the handler maps, over catching `InvalidOperationException` broadly.
- Repeating a transition that already happened (ship on `Shipped`) is a 409, not a silent success, so the admin page can show "already shipped".
- Cancelling is blocked once an order is `Shipped` or `Delivered`. Check the existing `MarkAsCancelled` guard and add the rule only if it is missing (U1 verifies it).
- `GetOrdersQuery` returns a lightweight `OrderSummaryDto` (id, user id, status, total, item count, `CreatedAt`), ordered by `CreatedAt` descending with `Id` as the tie-breaker, page size capped at 50. Status is validated against `OrderStatus`.
- `OrderDto` gains `CancellationReason` (nullable) and `UpdatedAt`. Both are additive.

### 4.2 Order API and gateway

- `OrdersController`: `GET /api/orders` (`[Authorize(Roles = "Admin")]`), `POST {id}/ship` and `POST {id}/deliver` (same). The new methods read the user id only for logging, never for authorisation of the target order.
- Route ordering: `GET /api/orders` and `GET /api/orders/mine` must not collide. `mine` stays a literal segment.
- The gateway `order-route` is `Authenticated` for every method, so no new route is required. Role enforcement happens in the service (spec 02 enforces auth in both places). If the gateway should also enforce `AdminOnly` on these paths, split the route as was done for Catalog (Q5).
- Every admin action logs the admin's `sub`, the order id and the old and new status.

### 4.3 Event contracts (`FStore.EventBus`)

- New, additive events: `OrderShippedEvent` and `OrderDeliveredEvent` (order id, user id, occurred-at). Nothing existing is renamed or changed.
- The Order service publishes them through its outbox in the same transaction as the status change (spec 04), so a saved status always has its event.
- Consumers must be idempotent, as for every saga consumer.

### 4.4 Order emails

- `IEmailSender` (`SendAsync(EmailMessage, CancellationToken)`) with two implementations: `SmtpEmailSender` (typed options `Email:{Host, Port, Username, Password, From, UseTls}`, `.Validate(...).ValidateOnStart()`; credentials require `UseTls=true`, and an external encrypted tunnel is not an exception) and `LoggingEmailSender` (writes the message to the log, used when `Email:Enabled` is false and always in `Testing` and Development by default).
- A consumer per event (`OrderPaid`, `OrderShipped`, `OrderDelivered`, `OrderCancelled`) builds a plain-text and HTML message from a small set of embedded templates. The message lists the order id, items and total, and for a cancellation the reason.
- Delivery guarantee: use SMTP with at-least-once delivery; do not claim exactly-once sending. After the relay accepts a message, record completion in `EmailLog` (`OrderId`, `Kind`, unique together) so later redeliveries are suppressed. If the relay accepts the message but the consumer fails before that record commits or the message is acknowledged, or duplicate deliveries overlap before completion is recorded, a retry/concurrent consumer can send a duplicate. This duplicate window is accepted; the unique key does not make SMTP and SQL atomic.
- Failure handling: an SMTP failure is retried by MassTransit's retry policy. After retries the message goes to `_error` and the order is unaffected, because the email consumers are separate from the saga consumers and use their own endpoints.
- The recipient address is not in any current event (Q4). Default: the Identity service exposes an internal lookup over HTTPS, and the notification consumer calls it with a typed client and a short timeout. Production validates the certificate for the configured Identity host name; plain HTTP is allowed only in Testing. If the address cannot be found, the email is skipped and logged, not retried forever.
- Secrets (`Email__Password`) come from `.env` only. `.env.example` lists the placeholders and `Email__Enabled` defaults to `false`.

### 4.5 Frontend

- `features/admin/orders/`: `AdminOrderListPage` (table, status filter pills, paging, status badge from the shared order status badges) and `AdminOrderDetailPage` (items, address, notes, reason, and one primary action button: "Ship order" when `Paid`, "Mark delivered" when `Shipped`, none otherwise).
- Hooks in `features/admin/hooks.ts`: `useAdminOrders(filters)`, `useShipOrder`, `useDeliverOrder`. Mutations invalidate the admin order list, the order detail and the user's own order queries (query keys are namespaced per user). A 409 shows the server message and refreshes the order.
- Routes `/admin/orders` and `/admin/orders/:id` under `AdminRoute`. The admin nav gets an "Orders" link next to "Products".
- Customer order detail and history show `CancellationReason` for cancelled orders. The status badge for `Shipped` and `Delivered` already exists from spec 08 (check in U6).
- Buttons are disabled while a mutation runs, so one click is one request.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Ship and deliver are `POST` actions, not a generic status `PUT` | The state machine stays in the domain. A client cannot set any status it likes |
| D2 | A repeated transition is 409, not 200 | The admin sees that someone else already did it, and no second event is published |
| D3 | Shipped and delivered events go through the outbox | A saved status and its event cannot disagree (spec 04) |
| D4 | Emails are driven by events, not called from handlers | The saga stays unaware of email. A broken mail server cannot cancel or stall an order |
| D5 | `IEmailSender` with a logging default | Development and tests need no SMTP server, and swapping a provider is one class |
| D6 | SMTP email delivery is at-least-once; `EmailLog` unique key (`OrderId`, `Kind`) suppresses redeliveries after completion is recorded | SMTP acceptance and the SQL log cannot be committed atomically, so a retry after acceptance but before the log/ack completes can send a duplicate |
| D7 | Role check in the service, plus the gateway's `Authenticated` | Matches spec 02. The gateway split is optional (Q5) |

## 6. Open Questions

1. **Delivery states.** Default: ship and deliver only, two buttons. Do you want a "Processing" status between `Paid` and `Shipped`? That is a new enum value and a domain change. *Needed before U1.*
2. **Cancel after payment.** Cancelling a `Paid` order has no refund path (backlog). Default: keep the current rule and show no admin cancel button. *Needed before U1.*
3. **Timestamps.** Default: `UpdatedAt` is enough and no migration is added. If you want `ShippedAt` and `DeliveredAt` for the customer ("Shipped on 5 Jan"), the answer adds an EF migration unit. *Needed before U1.*
4. **Where do emails live, and where does the address come from?** Default: a consumer in the Order service, with the address read from Identity through an internal, authenticated endpoint. Alternatives: add `Email` to `BasketCheckoutEvent` and store it on the order (an additive contract change plus a migration), or a new Notification service. *Needed before U3.*
5. **Gateway role split.** Default: no gateway change. Alternative: split `order-route` into read and admin routes, as for Catalog. *Needed before U5.*
6. **Email provider.** SMTP with `LoggingEmailSender` as the default. Which SMTP relay will production use (a transactional mail service, or none yet)? The code does not depend on the answer. *Needed before the first deploy, not before U4.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Order domain and application: ship and deliver commands, `GetOrdersQuery`, 409 mapping, `OrderDto` fields, tests | Order tests pass (section 9). A bad transition throws `ConflictException`, not a 500 |
| U2 | Order API: the three endpoints with role checks, tests | Order tests pass. Customer gets 403 on all three, admin 200, wrong state 409 |
| U3 | `FStore.EventBus`: `OrderShippedEvent`, `OrderDeliveredEvent`, and publish them through the outbox from U1's handlers | Build passes, existing events untouched. Handler tests assert the event is published once |
| U4 | Emails: `IEmailSender`, SMTP and logging senders, options, `EmailLog` (**EF migration, own unit**), consumers, templates, tests | Tests pass. A committed `EmailLog` suppresses later redeliveries; the SMTP-accepted-before-log/ack failure window and its duplicate risk are tested/documented, and a failing sender does not change the order status |
| U5 | Gateway: only if Q5 says to split the route | Gateway tests pass. Customer is rejected at the gateway for the admin paths |
| U6 | Frontend: admin order list and detail, hooks, nav link, routes, tests | Frontend lint, test and build pass. Buttons follow the order status |
| U7 | Frontend: show `CancellationReason` on customer order pages, tests | Frontend lint, test and build pass |
| U8 | Docs (section 10) and the end-to-end run (section 9) | The docs match the code, every scenario passes |

U5 is skipped if Q5 keeps the default. U4's migration is its own unit inside U4, and is also needed for Q3 only if that answer asks for timestamps (then it is a separate migration unit before U1).

## 8. Manual steps (you do these)

1. **Confirm the open questions** (section 6) before U1.
2. **Choose an SMTP relay** and put `Email__Host`, `Email__Port`, `Email__Username`, `Email__Password`, `Email__From` and `Email__Enabled=true` in the production `.env`. Send one test order to your own address before announcing it.
3. **Set up sender authentication** (SPF and DKIM for the `From` domain) with your mail provider, or confirmations will land in spam.
4. **Back up the Order database** before the migration reaches a non-disposable environment (`deployment.md`).

## 9. Tests and Verification

**Unit / integration**
- **Order application (U1):** ship succeeds only from `Paid` (and legacy `Confirmed`); deliver only from `Shipped`; every other status gives `ConflictException`; a missing order gives `NotFoundException`; a repeated ship is 409; a shipped order cannot be cancelled; `GetOrdersQuery` filters by status, pages, and orders stably; page size above 50 is capped.
- **Order API (U2):** a customer token gets 403 on `GET /api/orders`, ship and deliver; no token gets 401; an admin gets 200 and 409 as above; `GET mine` still returns only the caller's orders.
- **Events (U3):** one `OrderShippedEvent` per ship, one `OrderDeliveredEvent` per deliver, none on a 409.
- **Emails (U4):**
  - each event produces one message with the right subject, order id, total and, for a cancellation, the reason;
  - a redelivery after the successful send and `EmailLog` commit is suppressed;
  - if SMTP accepts a message but the consumer fails before `EmailLog` commits or the event is acknowledged, redelivery may send a duplicate (the documented at-least-once window);
  - a sender that throws is retried and then faulted without touching the order;
  - an unknown recipient skips the email and logs a warning;
  - `Email` options reject an empty host or an invalid port when enabled.
- **Saga (existing harness):** the checkout-to-`Paid` and declined-to-`Cancelled` scenarios still pass with the email consumers registered.
- **Frontend (U6, U7):** the list filters, pages and links to detail; the correct action button appears for `Paid` and `Shipped` and none for the rest; a 409 shows the server message and refreshes; a non-admin is redirected from `/admin/orders`; a cancelled order shows its reason.

**End to end (U8)**
1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass. In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass.
2. `docker compose up -d --build` (with `SEED_DEMO_DATA=true`, `Email__Enabled=false`): every container is healthy.
3. As a customer, check out a seeded product and reach `Paid`. The log shows the "paid" email message from `LoggingEmailSender`.
4. As admin, open `/admin/orders`, filter by `Paid`, open the order and click "Ship order". The status becomes `Shipped`, and a second click (in another tab) shows the 409 message.
5. Click "Mark delivered". The customer's order page shows `Delivered` after a refresh. The log shows the shipped and delivered messages, one each.
6. Check out the Pro Squat Rack (declined): the order ends `Cancelled`, stock is restored, the cart is repopulated, the customer page shows the reason, and one "cancelled" message is logged.
7. As a customer, call `POST /api/orders/{id}/ship` through the gateway: 403.
8. With a real SMTP relay (Manual step 2), one order sends the expected messages to your address; this verifies the nominal flow, not exactly-once delivery.
9. `git grep` finds no secrets in the tree (no SMTP password in any tracked file).

## 10. Docs to update when done

- `context/architecture.md`: the order state machine (`Pending → StockReserved → Paid → Shipped → Delivered`, `Cancelled` from the early states), the new events, the notification consumers, `IEmailSender`, `EmailLog`.
- `context/api-reference.md`: the three new Order endpoints, their roles and responses, `OrderDto` additions, the two new events.
- `context/deployment.md`: the `Email__*` variables, SPF and DKIM note, and what to do when messages land in `_error`.
- `context/ui-context.md`: admin orders list and detail, action buttons, cancellation reason display.
- `context/backlog.md`: remove items 1, 2 and the email part of 3; keep the real payment provider, refunds and Basket items.
- `context/progress-tracker.md`: units to Completed, decisions D1 to D7, answers to the open questions.
- `README.md`: the `Email__*` variables in the env table and the order lifecycle diagram.
- `.env.example`: the `Email__*` placeholders.

## 11. Definition of Done

- [ ] Units U1 to U8 (U5 only if applicable) complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx`, `dotnet test FStore.slnx`, and the frontend lint, test and build pass.
- [ ] Every end-to-end scenario in section 9 passes.
- [ ] Only an admin can list orders, ship and deliver. Invalid and repeated transitions return 409, never 500.
- [ ] Every status change publishes its event exactly once, through the outbox.
- [ ] A customer sees the new status and cancellation reason. Email delivery is at-least-once: completed `EmailLog` entries suppress later redeliveries, while a retry in the documented SMTP-accepted-before-log/ack window may duplicate a message.
- [ ] A broken or missing mail server never changes or blocks an order.
- [ ] Event changes are additive, EF migrations are in their own units, and no applied migration was edited.
- [ ] No NuGet or npm version changed, and `package-lock.json` and `.env` are untouched. No secret is committed.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 5 are answered, and the answers are recorded in `progress-tracker.md`. Question 6 is answered before the first deploy.
