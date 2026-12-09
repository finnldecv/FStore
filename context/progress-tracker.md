# Progress Tracker

Update this file after every meaningful implementation
change.

## Current Phase

- Phase 1 (checkout works end to end): the checkout saga (spec 01, U1–U8) is implemented, verified and committed (`74444c2`), and the gateway JWT validation and route policies are committed (`e1a6345`). The `Jwt:*` standardisation was finished in spec 02 U2.
- Phase 2 (security): spec 02 is committed (`40c0c20`). Spec 03 (`03-session-update.md`: refresh tokens, in-memory token, rate limiting, nginx headers, U1–U4) is committed (`1bacfdf`).
- Phase 3 (reliability and shared code) is split in two specs: `04-reliability.md` (outbox/inbox, idempotency, retry/DLQ, health, observability, migration flag; U1–U10) and `05-shared-code.md` (shared messaging extension, shared `ValidationBehavior`). Spec 04 is committed (`943b2ac`); it needed only `05` U1 (`AddFStoreMessaging`) first. Spec 05 is committed (`e90e666`).
- Phase 4 (CI, tests, frontend, docs) is split in two specs: `06-ci-test.md` (CI, prod compose, saga and gateway tests; U1–U6) and `07-frontend-docs.md` (route guards, frontend tests, README). Spec 06 is implemented (not committed); spec 07 (`07-frontend-docs.md`: route guards, frontend tests, runtime API URL, README; U1–U6) is implemented (not committed). Phase 4 is complete once both are committed.

- Phase 5 (UI upgrade): spec `08-ui-polish.md` (design system, Catalog image URL; C1, C2, U1–U6) is implemented (not committed). Phase 5 is complete once it is committed and the manual browser pass is done.

## Current Goal

- Review and commit specs 06 and 07 together as the Phase 4 commit (spec 06 §7 U6), then run the Docker checks listed under spec 07 (not run yet). Spec 07 open questions answered by their defaults: Q1 runtime API URL (spec 06 D2); Q2 `OrderDto.CancellationReason` left out; Q3 server-side "add N" left out; Q4 the web `README.md` is Vite template text, so it becomes a pointer to the root README; Q5 no OpenAPI/Scalar (D2); Q6 confirmed, `Header` already hides the Admin link for non-admins.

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
- **Feature spec 03, session update (U1–U4), implemented 2026-12-09:**
  - U1 Identity: `RefreshToken` entity + migration `AddRefreshTokens`, `IRefreshTokenService` (Infrastructure `RefreshTokenService`), `/login` now returns `{accessToken, expiresAt, user}` (the old `token` field is gone) and sets the cookie, new `/refresh` and `/logout`, rotation with an atomic claim and family revocation on reuse after a 10-second concurrent-refresh overlap. Session preparation completes before rotation; locked-out/deleted users can't refresh. `JwtOptions` gained `RefreshTokenDays`, `RefreshCookieSecure`, `RefreshCookiePath`.
  - U2 Gateway: global partitioned rate limiter by path and client IP (`RateLimitOptions`), 429 with `Retry-After` (exposed to CORS), forwarded headers only for configured proxies/networks. nginx: `nginx/default.conf.template` and `nginx/snippets/security-headers.conf.template` (envsubst of `API_ORIGIN`), compose passes `API_ORIGIN`, `RateLimiting__*`, `ForwardedHeaders__KnownNetworks__0`, `Jwt__Refresh*`. `.env.example` documents all of it.
  - U3 Frontend: `api/session.ts` (in-memory token, one shared refresh, generation-guarded `endSession`), `api/client.ts` (`withCredentials`, 401 interceptor that retries once, no loop), `AuthContext` (silent refresh with a loading spinner, async `logout`), `api/auth.ts` removed. Network and 503 refresh errors preserve the access token and don't redirect; a confirmed 401 clears it. Tests: `api/client.test.ts`, `AuthContext.test.tsx`.
  - U4 was previously verified on Docker (separate `fstore-verify` project, now removed): cookie flags, refresh rotation, reuse detection, logout, access-token lifetime, rate limiting and web security headers. Follow-up fixes cover the 10-second overlap and transient frontend failures with targeted tests; the full stack was not rerun for these follow-ups.
  - Follow-up verification: Identity unit tests (14) and integration tests (18) pass; the `client.test.ts` and `AuthContext.test.tsx` tests (10) pass; frontend lint and build pass. Compose config validation and the `fstore-finnshop-web` image rebuild pass. Full-stack Docker verification was not rerun for these follow-up changes.
- **Feature spec 04, reliability (U1–U10), implemented 2026-12-09, committed (`943b2ac`):**
  - Spec 05 U1 first (04 depends on it): `AddFStoreMessaging(config, env, serviceName, consumersAssembly, configureOutbox, configureRetry)` in `FStore.EventBus` (`serviceName` added to the spec signature for the queue prefix). Typed `RabbitMqOptions` from `ConnectionStrings:RabbitMq`, validated on start. Throws if the assembly has no consumers, logs the consumer list on start, in-memory transport in `Testing` / `USE_IN_MEMORY_MASSTRANSIT`. Catalog, Order, Payment and Basket call it and their own `AddMassTransit` blocks are gone (this also covers the 05 U2/U3 switch; 05 U4–U6 are still open). New `tests/FStore.EventBus.UnitTests` (in `FStore.slnx` and CI).
  - U1: `BasketCheckoutEvent.CheckoutId` (additive); Basket sets a new Guid per checkout.
  - U2/U3 Order: `AddFStoreOutbox<OrderDbContext>()` (outbox plus inbox on the endpoints, 7-day retention), `OrderEntity.CheckoutId` with a unique filtered index, migration `AddOutboxAndCheckoutId`. `CreateOrderCommandHandler` is idempotent on `CheckoutId` (lookup, plus a caught unique violation on a race); it now publishes **before** `SaveChanges` so the event lands in the outbox row of the same save. An empty `CheckoutId` is a legacy message.
  - U4 Catalog: outbox, migration `AddOutboxInbox`. The per-consumer retry definitions were removed (the shared policy covers `DbUpdateConcurrencyException`). `OrderCreatedConsumer` detaches only the `Product` entries on a stock failure instead of `ChangeTracker.Clear()`, which would also drop the inbox row.
  - U5 Payment: `IPaymentGateway` / `MockPaymentGateway` (same decline rule, in `Payment.Application/Gateways`), outbox, unique index on `PaymentRecords.OrderId`, migration `AddOutboxInboxAndUniqueOrderId`. A second delivery for a paid order is skipped with no charge and no new event. Payment now calls `AddApplication()`. The Payment Dockerfile copies the EventBus csproj.
  - U6 retry: 5 attempts in total, exponential 200 ms to 5 s; validation, `NotFound`, `Conflict`, `App` and `Unauthorized` exceptions are not retried; the rest ends in `<queue>_error`. Delayed redelivery dropped (Q2).
  - U7 health: `/health/live` and `/health/ready` on every API and the gateway (`FStore.Common/Health`). Ready = DbContext check, Redis check (Basket), MassTransit bus; Degraded counts as 503 (MassTransit reports a lost broker as Degraded). Compose healthchecks through bash `/dev/tcp`, `depends_on: service_healthy` for the gateway and for Basket on Catalog.
  - U8 observability: `AddFStoreObservability` (Serilog, JSON outside Development, `TraceId` / `Service` on every line; OpenTelemetry for ASP.NET Core, HttpClient, EF Core and the `MassTransit` source; OTLP only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; outbox polling queries filtered out). Optional Seq container, compose profile `observability`.
  - U9 `Database:MigrateOnStartup` (`DatabaseOptions`, `MigrateIfEnabledAsync<TContext>`; invalid value stops the app), used by Catalog, Order, Payment and Identity.
  - U10 verified on Docker (separate `fstore-verify` project on shifted ports, since removed): all APIs healthy and the gateway started last; with RabbitMQ stopped `/health/ready` is 503 and `/health/live` 200; with RabbitMQ stopped `POST /api/orders` saved the order and one `OutboxMessage` row, and after RabbitMQ returned the event was delivered and the saga continued; a replayed `BasketCheckoutEvent` (new message id, same `CheckoutId`) left one order and a replayed `OrderConfirmedEvent` left one payment; nothing stayed in any queue after normal checkouts; one checkout is a single trace over gateway, Basket, Catalog, Order and Payment in Seq; with the flag off the service starts, does not migrate and does not create the database. The real-broker `_error` scenario was **not** run; it is covered by the in-memory tests (`AlwaysFailingConsumerIsRetriedFiveTimesThenFaulted`, `ErrorsThatCanNeverSucceedAreNotRetried`).
  - Tests added: EventBus (11: options, no-consumers throw, consumer registration, retry then success, five attempts then fault, no retry for `NotFound`), Order handler (duplicate `CheckoutId`), Payment (one charge and one event for two deliveries, gateway rule), Basket (distinct `CheckoutId`), Common (`DatabaseOptions`), Catalog integration (inbox dedupes a repeated `MessageId`, reservation event is delivered from the outbox, health endpoints). `dotnet build` and `dotnet test FStore.slnx` pass.
- **Feature spec 05, shared code (U1–U6), implemented 2026-12-09, committed (`e90e666`):**
  - U1–U3 were done with spec 04 (see above): `AddFStoreMessaging` in `FStore.EventBus` and Catalog, Order, Payment, Basket switched. `git grep AddMassTransit src/Services` finds nothing; Identity does not use the bus.
  - U4: `ValidationBehavior<,>` moved to `FStore.Common/Behaviors` with `AddValidationBehavior()`. The Catalog and Order copies are deleted; both `AddApplication` methods call the helper.
  - U5: Basket `AddApplication` registers it (Basket.Application now references `FStore.Common`). The `CheckoutBasketValidator` is active, so an invalid checkout returns 400 `Validation Failed`. Nothing in the existing Basket tests relied on unvalidated input. The handlers' own length/empty checks stay as a second guard for direct handler calls.
  - U6: `git grep "class ValidationBehavior"` finds one definition. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass. The Docker start-up scenario (section 9 step 4) was **not** re-run: the change is DI-only and the consumer list is covered by tests.
  - Tests added: Common `ValidationBehaviorTests` (no validators, valid, failure stops `next`, all validators run), Basket integration (invalid checkout is 400), and a `ConsumerRegistrationTests` in each of the Basket, Catalog, Order and Payment unit-test projects (every consumer in the Application assembly is registered).
  - Open Questions: Q1 `FStore.Common` already references FluentValidation 12 and MediatR 11, so no new package. Q2 Identity neither publishes nor consumes, so it does not call `AddFStoreMessaging`. Q3 every service's tests use the in-memory transport in `Testing`. Decisions D1–D4 implemented as written.
- **Feature spec 06, CI, tests and production compose (U1–U6), implemented 2026-12-09, not committed yet:**
  - U1 CI: `ci.yml` rewritten. One `dotnet restore/build/test FStore.slnx` (Release) with a TRX logger and a `test-results` artifact (`if: always()`), then frontend `npm ci`, lint, test and build. Debug steps and per-project loops removed, `concurrency` (cancel in progress) added, job timeout 30 min. `package-lock.json` is untouched.
  - U2 Docker: `docker` job has `needs: build-and-test` and `if: push && refs/heads/master`. One matrix entry per image (`catalog-api`, `basket-api`, `order-api`, `identity-api`, `payment-api`, `apigateway`, `web`; same names as before), image owner from `GITHUB_REPOSITORY_OWNER` lower-cased, tags `<sha>` and `latest`, per-image gha cache scope. The web build arg is `VITE_API_BASE_URL=${{ vars.PUBLIC_API_ORIGIN }}` (only for the web image). The job itself has not run on GitHub yet.
  - U3 Prod compose: `docker-compose.prod.yml` (images from GHCR, `${GHCR_OWNER:?}`, `IMAGE_TAG`, `Production`, `restart: unless-stopped`, only web and gateway ports published, `PUBLIC_API_ORIGIN` required, web healthcheck added, Seq UI on loopback). `.env.example` documents `GHCR_OWNER`, `IMAGE_TAG`, `WEB_PORT`, `GATEWAY_PORT` and the CI repository variable. Runtime API URL: nginx serves `/config.js` from `API_ORIGIN`, `index.html` loads it, `public/config.js` is the dev stand-in. The frontend does not read it yet (spec 07 U4), so the page still calls the build-time `VITE_API_BASE_URL` until then.
  - U4 Saga test: new `tests/FStore.Saga.IntegrationTests` (in `FStore.slnx`): success to `Paid` (stock 10 to 7, one charge), decline over $10,000 (`Cancelled`, stock back, cart restored), stock failure (`Cancelled`, no stock change, no payment), duplicate `CheckoutId` (one order, one charge). Real consumers on the MassTransit harness, in-memory databases, a fake `IBasketRepository`. Asserts poll the state with a bounded timeout (no fixed wait). Checked by hand: removing the Catalog `OrderCancelledConsumer` registration fails the decline test.
  - U5 Test debt: `CatalogApiFactory` Respawn now ignores `__EFMigrationsHistory`, with `MigrationHistoryTests`. New `tests/FStore.ApiGateway.IntegrationTests` (in `FStore.slnx`): the real gateway over a stub backend, route policies (catalog GET anonymous, write 401/403/admin ok, basket and order 401 and ok, identity anonymous, a tampered token is 401) and the 429 with `Retry-After`.
  - U6 verification: Every test project passes (ApiGateway 12, Common 33, Identity 14+18, EventBus 11, Catalog 28+22, Order 65+10, Basket 27+13, Payment 8, Saga 4). A single parallel `dotnet test FStore.slnx` run on this 7 GB Docker Desktop, next to the dev stack, once failed two Catalog integration tests with SQL Server `FAIL_PAGE_ALLOCATION` (several SQL containers at once); each project passes when run alone, so it is a memory limit of this machine, not a code fault. `docker compose -f docker-compose.prod.yml config` passes with a filled env. Local prod run on images tagged like the GHCR ones (project `fstore-prodverify`, ports 25000/25173, since removed): every container healthy, only the web and gateway ports published, `/config.js` carries `PUBLIC_API_ORIGIN`, a checkout reached `Paid` (stock 10 to 8) and a $12,000 order ended `Cancelled` with stock back at 5 and the cart repopulated. Frontend `npm run lint`, `npm run test -- --run` (33 tests) and `npm run build` pass.
  - Not done or not verifiable here: the GitHub run itself (PR skips images, master pushes seven images, a failing test blocks the push) and the "deliberately failing test" CI check. Decisions D1–D5 of the spec were implemented as written.
  - Open Questions answered by their defaults (change if you disagree): Q1 TRX artifact only, no third-party test-report action. Q2 PRs skip the Docker job. Q3 runtime API URL (D2). Q4 a new `FStore.Saga.IntegrationTests` project. Q5 gateway tests added. Q6 still open, see Open Questions.
- **Feature spec 07, frontend route guards, tests and docs (U1–U6), implemented 2026-12-09, not committed yet:**
  - U1: `shared/ProtectedRoute.tsx` (`ProtectedRoute`, `AdminRoute`; layout routes, spinner while `isLoading`, never redirect then) and `shared/returnPath.ts`. `App.tsx` restructured as in the spec, stray `\` removed. `LoginPage` returns to `location.state.from` with `replace`, only for an in-app path. D1–D5 implemented as written.
  - U2: `index.css` cut to a 4-line stub (the Vite starter rules: `#root` width/centring, `h1` 56px, `.counter`, `code`, dark vars). The unused `App.css` (the `.hero` rules, never imported) is deleted. The web `README.md` was the Vite template, so it is now a pointer to the root README (Q4).
  - U3 tests: `ProtectedRoute.test.tsx`, `returnPath.test.ts`, login-return cases in `LoginPage.test.tsx`, `AdminPages.test.tsx` (list, delete confirmation, create/edit validation and payloads), `OrderPages.test.tsx` (history badges/empty/error, detail items/totals/badge, cancel rules). The basket-mutation checks were already covered by `api/basket.test.ts`, `CartPage.test.tsx` and `ProductCard.test.tsx`.
  - U4: `api/config.ts` (`resolveApiBaseUrl`: runtime `window.__APP_CONFIG__.apiOrigin`, then `VITE_API_BASE_URL`, then `http://localhost:5000`) used by `api/client.ts` and `api/session.ts`; `config.test.ts` covers the order.
  - U5: README: Mermaid saga sequence diagram, auth/session section, full env table (names as in `.env.example`, e.g. `RATE_LIMIT_*`, `JWT_REFRESH_TOKEN_DAYS`), production deploy and rollback steps, secret rotation, `_error` runbook, Testing/CI text, OpenAPI claim removed (`git grep -i openapi README.md` is empty).
  - U6: `ui-context.md`, `architecture.md` and `CLAUDE.md` (Commands: no `/openapi`, CI description) synced.
  - **Changes beyond the written spec, needed by the tests:** the order detail page had no cancel button, so a `Cancel Order` button (confirm, then `cancelOrder`) now shows for `Pending`/`StockReserved`/`Paid`/`Confirmed`, and its empty Qty and Price cells now render; status badges use one shared `OrderStatusBadge` (history used the old map without `StockReserved`/`Paid`); `ProductFormPage` validates in JS (name, category, price > 0, stock >= 0; the price input is `min="0.01"`), its labels are now linked to the inputs (`controlId`), and the edit form no longer initialises before the product has loaded (it could open blank).
  - Verified: `npm run lint`, `npm run test -- --run` (71 tests, 12 files) and `npm run build` pass. **Not run:** `dotnet build/test` (no backend file changed in this spec), the browser manual pass (spec §8), the UI checkout/decline run, and the README's prod deploy steps against `docker-compose.prod.yml` (spec §9 steps 3, 4 and 6).
- **Things found and fixed beyond the written spec** (needed for the saga to work):
  - Catalog and Basket both consume `OrderCancelledEvent` and shared one `OrderCancelled` queue, so they would have competed for each message. Every service now sets `KebabCaseEndpointNameFormatter("<service>", false)`, giving queues like `catalog-order-cancelled`, `basket-order-cancelled`, `order-stock-reserved`, `payment-order-confirmed`. Old PascalCase queues on an existing broker are orphans and should be deleted.
  - Catalog never ran `MigrateAsync()` at startup (the other services do), so a fresh Docker run had no Catalog schema and the new migration would never apply. Added it to `FStore.Catalog.Api/Program.cs`.

- **Feature spec 08, UI polish (C1, C2, U1–U6), implemented 2026-12-09, not committed yet:**
  - C1: `Product.ImageUrl` (`string?`, max 2048), configuration, migration `AddProductImageUrl` (one nullable column).
  - C2: `ImageUrl` (optional, trailing, default null) on `CreateProductCommand`, `UpdateProductCommand` and `ProductDto`; shared `ImageUrlRules.MustBeValidImageUrl` (empty, or absolute http/https up to 2048; `javascript:`, `data:`, relative and `ftp:` rejected); handlers trim and store null for empty. Tests: `ImageUrlTests` (validators, create/update handlers) and two Catalog integration tests (round trip, `javascript:` is 400). Catalog unit 41 and integration 24 pass.
  - U1: `styles/{tokens,theme,buttons,forms,badges,components}.css`, `@fontsource/inter` (400/600/700; the only new dependency), `index.css` reduced to a `#root` rule. **Ruling:** `--text-muted` darkened `#6B7280` to `#5B6270` (4.31:1 on the page failed AA) and `--accent-primary-strong #C20500` added for red text (`#E10600` is 4.43:1).
  - U2: new `Header` (account dropdown, cart icon with count dot, hamburger, active underline), `Layout` (1280px container), `PageHeader` with breadcrumbs (product detail, order detail, admin form).
  - U3: `ProductImage`, `ProductCard` (single link, round add button), category pills, restyled slider, product detail with segmented quantity stepper and breadcrumb; `Product.imageUrl?` in `api/catalog.ts`. Fixed the detail typos ("In sotck", "Add to Card").
  - U4/U5: cart, checkout, success (green check, link to orders), orders, order detail, login/register (420px card, password show/hide toggle `PasswordInput`), admin list and form (Image URL field with live preview, ProblemDetails `errors` shown). Page-level `Container`s removed (Layout owns the container).
  - **Deviations from the spec (kept to avoid behaviour or test changes):** the cart row quantity stays a number input (no segmented stepper there); the order detail's "Back to Orders" button became the breadcrumb; the success page links to `/orders` (the route has no order id); the product form now always sends `imageUrl` (empty string clears it) and `AdminPages.test.tsx` expects it; the category `Form.Select` is replaced by pills.
  - Tests: `Header.test.tsx`, `ProductListPage.test.tsx` (pills filter and All clears), `orderStatus.test.tsx`, `ProductCard.test.tsx` updated (link, add button by aria-label, placeholder, broken image), password toggle in `LoginPage.test.tsx`. `npm run lint`, `npm run test -- --run` (88 tests, 15 files) and `npm run build` pass.
  - **Not run:** the browser manual pass at 360/768/1440px and the Lighthouse run (no Chrome in this environment), the Docker UI checkout, and the existing-database upgrade check (the migration is one additive nullable column). Follow-ups: image upload/storage, sale/new/rating data, an allow-list or CSP `img-src` for image hosts, a cart-row stepper. Decisions D1–D10 implemented as written.

## In Progress

- Spec 06 is implemented and tested but **not committed** (commit it with spec 07 as the Phase 4 commit). Specs 04 (`943b2ac`) and 05 (`e90e666`) are committed.
- Spec 04 open questions, answered by assumption (user may change): Q1 inbox/outbox retention **7 days**; Q2 **no delayed-message plugin**, so delayed redelivery is dropped and only immediate exponential retries are used (the spec allows this); Q3 **Seq** as the optional compose profile (`observability`).
- Spec 02 assumptions used (open questions not yet answered by the user): another user's order returns 404 (Q1), a basket quantity above stock is rejected with 400 (Q2), nobody can self-register as Admin and the role is never read from the request body (Q3, verified: `RegisterCommand` has no role field).
- Spec 01 assumptions (see Open Questions) still stand: `Paid` is the new success status, no refund on cancelling a paid order, the cart is restored on every cancel.

## Next Up

Phase 1 units 2–7 below are done (see Completed: spec `context/feature-specs/01-saga-update.md`, which also fixed the compose `__` typo from unit 1). Unit 8 (route policies) is committed. Unit 1's `Jwt:*` standardisation is folded into spec 02 U2.

Phase 2 (security) and Phase 3 (specs 04 and 05) are done and committed. Phase 4: spec 06 is implemented (uncommitted); next is spec 07.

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

- **Spec 04 follow-ups:**
  - Basket has no outbox, so with RabbitMQ down checkout returns 504 (the publish times out). If the broker comes back the event can still be delivered and an order created even though the user saw an error. Order's `CheckoutId` check keeps it to one order. Decide whether Basket should fail faster or report this differently.
  - Q1 (7-day outbox/inbox retention), Q2 (no delayed redelivery) and Q3 (Seq) were answered by assumption; change them if you prefer otherwise. Compose already pins `datalust/seq:2024.3`.
  - Existing `PaymentRecords` with duplicate `OrderId` would make the new unique-index migration fail. None were seen locally; check production data first.
  - The `_error` runbook is now in the README (spec 07 U5); it has not been followed against a real broker.
- **Spec 03 questions, resolved:**
  - Q1 parallel refresh from two tabs: a **10-second overlap window** avoids revoking the winning successor; replay after the window still revokes the family.
  - Q2 access-token lifetime: resolved in the spec (15 min, no per-request revocation check).
  - Q3 TLS/HSTS: assumed a TLS-terminating reverse proxy in production. HSTS is sent but only works behind TLS. The proxy's CIDR goes in `TRUSTED_PROXY_NETWORK`, otherwise every client behind it shares one rate-limit bucket (on Docker Desktop even direct clients arrive from the bridge IP). The web and API origins must be same-site.
  - Follow-ups: cleanup job for expired `RefreshTokens` (Phase 3); the CSP allows `style-src 'unsafe-inline'` (React inline styles) and `img-src https:`.

- **Implemented on assumption, awaiting the user's confirmation** (spec 01, section 7):
  - Cart restore: **merge**, summing quantities, on every cancellation including a user cancel (D4; spec Q3 asks whether user cancels should restore the cart).
  - Cancelling an order that's already `Paid`: today's behaviour kept (allowed before `Shipped`, stock released, **no refund**, a Warning is logged if a payment lands on a cancelled order). Spec Q2 options: (a) block, (b) add a `RefundRequestedEvent`, (c) keep. Implemented (c).
  - Success status named `Paid`, with `Confirmed` kept as legacy (spec Q1).
- **Spec 02 follow-ups to decide** (found while implementing):
  - `POST /api/orders` still takes `unitPrice` from the client. The frontend never calls it (checkout goes through Basket, which re-prices), but any logged-in user can post an order with any price. Options: restrict it to `AdminOnly`, remove it, or price the items from Catalog. Not changed because the spec only moves the user id to the token.
  - The spec lists Admin "list / ship / deliver" order endpoints, but none exist (`MarkAsShipped` is domain-only), so no `AdminOnly` policy was attached. Add the endpoints in a later spec if wanted.
  - `PUT /api/basket/items` sets an absolute quantity. The frontend's "add to cart" reads the current quantity and then sets the sum, so two simultaneous adds of the same product can still lose one (a much smaller window than before, when the whole basket was read and rewritten). A server-side "add N" would remove it.
  - Basket now has the shared `ValidationBehavior` (spec 05). Its handlers still repeat the quantity, address and length checks; remove the duplicates if you prefer validators only.
  - `ICatalogClient` lives in `Basket.Infrastructure` (next to `IBasketRepository`), not in Application as the spec said, because Application already references Infrastructure and not the other way round.
- `OrderDto` doesn't expose `CancellationReason`, so the reason is only visible in the database. Consider adding it when the frontend badges are done (Phase 4).
- Which production domain and API base URL (spec 06 Q6)? The prod compose takes `PUBLIC_API_ORIGIN` and `GHCR_OWNER` as placeholders, but the gateway CORS origins are still hard-coded in `FStore.ApiGateway/Program.cs` (`localhost`, `https://fstore.com`), so a different production domain needs a gateway change (a configurable CORS origin list) in a later spec. The refresh cookie and the same-site rule also depend on the real domain.
- Set the GitHub repository variable `PUBLIC_API_ORIGIN` (only the fallback baked into the web bundle) before the first master push.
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
- `index.css` was cleaned up in spec 07 U2, so the pages now use Bootstrap's base font size (the starter set 18px) and a full-width layout. Take a quick look at the home, cart and admin pages in a browser.
- CI now runs the whole solution (`dotnet test FStore.slnx`), including the Saga and ApiGateway integration tests, and uploads a TRX artifact.
- A stack started before spec 02 (`fstore-*` containers) still runs the old code and old `JwtSettings` env. Rebuild it with `docker compose up -d --build` after creating a new `.env`. Spec 02 was verified in a separate `fstore-verify` project on ports 25000+, now removed.
- `CatalogApiFactory` Respawn table name is fixed (`__EFMigrationsHistory`, spec 06 U5).
- Docker Desktop on this machine sometimes fails to forward host port `5004` (Identity) while the container is healthy. It's an environment glitch, not a code issue.
- **Orders cache leak fixed (frontend).** `['orders']` and `['order', id]` were not namespaced per user and nothing cleared the cache on logout, so with `staleTime` 60s a second user logging in on the same tab saw the previous user's orders. Keys are now `['orders', userId]` and `['order', userId, id]` (queries disabled until `userId` exists); regression test in `OrderPages.test.tsx`.
