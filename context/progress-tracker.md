# Progress Tracker

Update this file after every meaningful implementation
change.

## Current Phase

- Phase 1 (checkout works end to end): the checkout saga (spec 01, U1–U8) is implemented, verified and committed (`74444c2`), and the gateway JWT validation and route policies are committed (`e1a6345`). The `Jwt:*` standardisation was finished in spec 02 U2.
- Phase 2 (security) in progress. Spec 02 (`context/feature-specs/02-security-update.md`, U1–U6) is implemented and verified end to end on Docker, not committed yet. Spec 03 (`03-session-update.md`: refresh tokens, in-memory token, rate limiting, nginx headers) has not started.

## Current Goal

- Phase 2 part 2: implement spec 03 (refresh-token cookie, access token in memory, gateway rate limiting, nginx security headers). Answer its three open questions first.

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
- **Feature spec 02, security update (U1–U6), implemented 2026-12-09:**
  - U1: `UnauthorizedException` (401), `ConflictException` (409) and `ServiceUnavailableException` (503, new, needed for the Catalog outage case) in `FStore.Common`. `ExceptionMiddleware` now writes `application/problem+json` with `traceId` (plus an `error` field kept for the existing frontend), a generic 500 and the full exception only in the server log. Identity: bad login is a 401 with one generic message, register failures are a 400. New `tests/FStore.Common.UnitTests` project (added to `FStore.slnx` and CI).
  - U2: `AddFStoreJwtAuth`, `JwtOptions` (`Jwt:{Issuer,Audience,SigningKeyBase64,AccessTokenMinutes}`), `ICurrentUser` / `HttpContextCurrentUser` and the policies `Authenticated`, `AdminOnly`, `CustomerOrAdmin` in `FStore.Common/Auth`. Used by the gateway, Identity, Catalog, Basket, Order and Payment. The duplicated JWT code in Catalog, the gateway and Identity is gone. Options are validated on start, so a bad key stops the app with a clear message.
  - U3: no committed secret. `appsettings*.json` hold placeholders (`SigningKeyBase64: ""`, `Password=SET_VIA_USER_SECRETS`). Compose reads everything from `.env` with `${VAR:?}` for required ones and now passes `Jwt__*` to every service that validates tokens. `.env.example` lists every variable. CI generates a throw-away JWT key. The admin seed fails fast outside `Testing` and never changes an existing admin; in `Testing` with no config it seeds nothing (the old `Admin123!` fallback is gone).
  - U4: Basket is `[Authorize]`, always the caller's own: `GET/DELETE /api/basket`, `PUT /api/basket/items {productId, quantity}` (absolute quantity, 0 removes the line), `POST /api/basket/checkout {shippingAddress, notes}`. Name, price and stock come from Catalog through `ICatalogClient` (typed HttpClient, 3 s timeout, 60 s Redis cache `catalog:product:{id}`); checkout re-fetches every line with the cache bypassed and rejects missing or out-of-stock lines with a 400. Catalog down is a 503. The price-change and product-deleted consumers drop the cache key. The old create/update commands are removed.
  - U5: Order is `[Authorize]`: `GET /api/orders/mine`, `GET /api/orders/{id}`, `DELETE /api/orders/{id}`, `POST /api/orders` (user from the token). Ownership is enforced in the handlers through a `Requester`; another user's order is a 404, an Admin may access any. The saga's own `CancelOrderCommand` passes no requester. Payment uses the shared auth (it has no endpoints). Gateway: `catalog-read-route` (GET/HEAD, anonymous), `catalog-write-route` (`AdminOnly`), basket and order `Authenticated`. Frontend: `api/basket.ts` (`getBasket`, `setBasketItem`, `addToBasket`, `clearBasket`, `checkoutBasket`) and `api/order.ts` (`getMyOrders`) carry no user id, price or name; cart, product and checkout pages follow.
  - U6: verified end to end on Docker (a separate `fstore-verify` project on shifted ports): 23 scripted checks through the gateway passed (tampered price ignored, over-stock 400, no cross-user access, new price used at checkout and the saga still reaches `Paid`, catalog read anonymous / write 403 for a customer / 201 for admin, 401 on every protected route without a token, 401/400 problem details, generic 500 with the same `traceId` in the server log, empty signing key refuses to start). `git grep` finds none of the old key, SA password or admin password in tracked files.
  - Tests added: Common (middleware, JWT options, `ICurrentUser`), Identity (401/400, fail-fast on missing admin settings or signing key), Basket (set-item, checkout, price consumer, controller auth with real signed JWTs and a fake Catalog client), Order (ownership handlers, controller auth with real signed JWTs), Catalog (read anonymous / write Admin attributes, `stockQuantity` in the response), frontend (`api/basket.test.ts`, cart quantity and remove). Everything passes under `dotnet test FStore.slnx`; `npm run lint`, `npm run test -- --run` and `npm run build` pass.
- **Things found and fixed beyond the written spec** (needed for the saga to work):
  - Catalog and Basket both consume `OrderCancelledEvent` and shared one `OrderCancelled` queue, so they would have competed for each message. Every service now sets `KebabCaseEndpointNameFormatter("<service>", false)`, giving queues like `catalog-order-cancelled`, `basket-order-cancelled`, `order-stock-reserved`, `payment-order-confirmed`. Old PascalCase queues on an existing broker are orphans and should be deleted.
  - Catalog never ran `MigrateAsync()` at startup (the other services do), so a fresh Docker run had no Catalog schema and the new migration would never apply. Added it to `FStore.Catalog.Api/Program.cs`.

## In Progress

- Spec 02 is implemented but **not committed**. Commit it as the Phase 2 part-1 commit once the user has reviewed it. Do the manual steps in Session Notes first or right after.
- Spec 02 assumptions used (open questions not yet answered by the user): another user's order returns 404 (Q1), a basket quantity above stock is rejected with 400 (Q2), nobody can self-register as Admin and the role is never read from the request body (Q3, verified: `RegisterCommand` has no role field).
- Spec 01 assumptions (see Open Questions) still stand: `Paid` is the new success status, no refund on cancelling a paid order, the cart is restored on every cancel.

## Next Up

Phase 1 units 2–7 below are done (see Completed: spec `context/feature-specs/01-saga-update.md`, which also fixed the compose `__` typo from unit 1). Unit 8 (route policies) is committed. Unit 1's `Jwt:*` standardisation is folded into spec 02 U2.

Phase 2 (security) is split in two specs. `context/feature-specs/02-security-update.md` is implemented (see Completed). Next is `context/feature-specs/03-session-update.md` (refresh tokens, in-memory token, rate limiting, nginx headers; units U1–U4, three open questions). Its prerequisite (shared `AddFStoreJwtAuth`, ProblemDetails, secrets) is done.

Phase 1 units, in order (all done; unit 1's `Jwt:*` standardisation and the compose fix landed with spec 02, unit 8 in commit `e1a6345`):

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
- **Spec 02 follow-ups to decide** (found while implementing):
  - `POST /api/orders` still takes `unitPrice` from the client. The frontend never calls it (checkout goes through Basket, which re-prices), but any logged-in user can post an order with any price. Options: restrict it to `AdminOnly`, remove it, or price the items from Catalog. Not changed because the spec only moves the user id to the token.
  - The spec lists Admin "list / ship / deliver" order endpoints, but none exist (`MarkAsShipped` is domain-only), so no `AdminOnly` policy was attached. Add the endpoints in a later spec if wanted.
  - `PUT /api/basket/items` sets an absolute quantity. The frontend's "add to cart" reads the current quantity and then sets the sum, so two simultaneous adds of the same product can still lose one (a much smaller window than before, when the whole basket was read and rewritten). A server-side "add N" would remove it.
  - Basket has no `ValidationBehavior` yet (Phase 3 moves it into `FStore.Common`). Until then the new Basket handlers check quantity, address and length themselves, and the FluentValidation validator classes there are inactive.
  - `ICatalogClient` lives in `Basket.Infrastructure` (next to `IBasketRepository`), not in Application as the spec said, because Application already references Infrastructure and not the other way round.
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

Security spec decisions (D1–D7, `context/feature-specs/02-security-update.md` §6):

- **D1** The user identity comes only from the token (`sub`). No `userId` in any client route or body.
- **D2** One shared `AddFStoreJwtAuth` in `FStore.Common`, one `Jwt` config section everywhere.
- **D3** Auth is enforced at the gateway and in every service.
- **D4** Basket calls Catalog over HTTP (short Redis cache), and checkout bypasses the cache.
- **D5** Someone else's order is a 404, not a 403.
- **D6** A 500 is generic; the detail is only in the server log, linked by `traceId`.
- **D7** A missing secret stops the app at startup instead of falling back to a default.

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

- **Manual steps for the user (pending, spec 02 §8).** The code no longer contains the old values, but they are still valid and still in git history (commits such as "Add key"):
  1. Rotate the JWT signing key (new Base64 key in `.env`, redeploy; all current tokens stop working).
  2. Rotate the SQL `sa` password (in `.env` **and** inside SQL Server with `ALTER LOGIN sa WITH PASSWORD = ...`, or recreate the volume if the data is disposable).
  3. Change the existing admin account's password explicitly. `ADMIN_PASSWORD` only applies when the admin is first created.
  4. Optionally purge the old values from history with `git filter-repo` and force-push. Treat them as compromised either way.
  5. Create `.env` from `.env.example` (it needs `RABBITMQ_USER/PASS` and `ADMIN_EMAIL/PASSWORD` now, and `JWT_SECRET_KEY`). The existing `.env` in the working directory was not touched.
- `src/Apps/FStore.Web/src/index.css` still holds leftover Vite starter styles (`#root` fixed width, centred text, `.hero`). Clean it up in Phase 4.
- CI currently runs no Payment or gateway tests. Phase 4 adds them. (`FStore.Payment.UnitTests` now exists and is in `FStore.slnx`, but check `.github/workflows/ci.yml` picks it up.)
- A stack started before spec 02 (`fstore-*` containers) still runs the old code and old `JwtSettings` env. Rebuild it with `docker compose up -d --build` after creating a new `.env`. Spec 02 was verified in a separate `fstore-verify` project on ports 25000+, now removed.
- `CatalogApiFactory` (Catalog integration tests) ignores the table `_EFMigrationsHistory` in Respawn, but the real name is `__EFMigrationsHistory`, so migration history is wiped between tests. Harmless today; fix it with the Phase 4 test work.
- Docker Desktop on this machine sometimes fails to forward host port `5004` (Identity) while the container is healthy. It's an environment glitch, not a code issue.
