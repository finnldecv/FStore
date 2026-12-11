# FStore — Production-Readiness Plan

## Context
I reviewed the whole repo (.NET 10 microservices, React 19, YARP, RabbitMQ/MassTransit 8.5, MediatR 11).
FStore is meant to be a **real production app**, deployed with **Docker Compose on a VPS**. Today the checkout
saga can't complete, Basket and Order have no auth, and the server trusts prices sent by the client.

Decisions from the user:
- Catalog reserves stock.
- Auth is enforced at both the gateway and the services.
- Payment stays a mock behind an `IPaymentGateway` interface.
- Sessions use a refresh token in an httpOnly cookie.
- Delivery is phased, one commit per phase. Each phase must build and pass tests before the next starts.

Stay on MassTransit 8.x and MediatR 11.x (v9 and v13+ are commercially licensed).

### Key review findings (verified)
- Nothing publishes `OrderConfirmedEvent`, so Payment never runs and orders stay `Pending`.
- Basket and Payment register consumers with `typeof(Program).Assembly`, but the consumers live in `*.Application`. So they are never registered.
- Payment has no EF migrations.
- The uncommitted gateway change reads the `Jwt:*` section, but config supplies `JwtSettings:*`, so the gateway crashes at startup. It also makes the catalog require auth.
- `docker-compose.yml` basket-api uses `ConnectionStrings_BasketDb` (needs `__`).
- `appsettings.Development.json` JWT key in Identity isn't valid Base64.
- Basket and Order are open to anyone (IDOR): any caller can act on any userId.
- Prices are set by the client.
- The JWT key, SA password and admin password are committed.
- `ExceptionMiddleware` leaks exception chains. Auth handlers throw a generic `Exception`, which becomes a 500.
- No outbox or idempotency.
- The README claims stock reservation and restore-cart compensation that don't exist.

---

## Step 0: Save this plan to the repo (first action after approval)
- Write this plan's full content to `docs/project-plan.md`. The `docs/` folder doesn't exist yet, so create it.
- Then **stop** and let the user review it before starting Phase 1.

## Phase 1: Checkout works end to end
New saga: Basket publishes `BasketCheckoutEvent`. Order creates a Pending order and publishes `OrderCreatedEvent`.
**Catalog** reserves stock and publishes `StockReservedEvent` or `StockReservationFailedEvent`. Order consumes
`StockReservedEvent`, sets the status to `StockReserved` and publishes `OrderConfirmedEvent`. Payment publishes
`PaymentProcessedEvent`. Order then sets `Paid`/`Confirmed`, or `Cancelled` and publishes `OrderCancelledEvent`.
Catalog consumes `OrderCancelledEvent` and releases the stock. Basket consumes it and restores the cart.

- `BuildingBlocks/FStore.EventBus/Events/`:
  - add `StockReservedEvent`;
  - add `Items` to `OrderCancelledEvent` (needed to release stock and restore the cart);
  - rename the file `OrderCancelEvent.cs` to `OrderCancelledEvent.cs`.
- Catalog:
  - add `Consumers/OrderCreatedConsumer` (reserves stock in one transaction, all items or none);
  - add `Consumers/OrderCancelledConsumer` (releases stock);
  - add `Product.ReserveStock/ReleaseStock` domain methods;
  - add a `rowversion` concurrency token on Product, with a migration.
- Order:
  - add a `StockReservedConsumer`;
  - extend `OrderStatus` with `StockReserved` and `Paid`;
  - make `PaymentProcessedConsumer` tolerate statuses it has already handled;
  - add `Items` when publishing the cancel event in `CancelOrderCommandHandler`.
- Basket: add `Consumers/OrderCancelledConsumer` to restore the cart. Payment: add the initial EF migration.
- Fix consumer registration in all services: `x.AddConsumers(typeof(<Application>.DependencyInjection).Assembly)`.
- Config fixes:
  - compose `ConnectionStrings__BasketDb` / `__RabbitMq`;
  - Order and Payment get JWT and RabbitMQ env vars where needed;
  - Identity dev key becomes valid Base64;
  - resolve the gateway `Jwt` vs `JwtSettings` mismatch: standardise on **`Jwt:{Issuer,Audience,SigningKeyBase64,AccessTokenMinutes}`** everywhere (Identity `JwtOptions.SectionName`, Catalog, CI env, compose).
- Gateway route policies: identity is `anonymous`. Catalog GET is anonymous, so split the route: `catalog-read-route` (GET, anonymous) and `catalog-write-route` (`AdminOnly`). Basket and order use `Authenticated`.

## Phase 2: Security
- **Shared auth in BuildingBlocks**: add `FStore.Common/Auth/JwtAuthenticationExtensions.AddFStoreJwtAuth(config)`,
  with options validation copied from Identity `Program.cs`. Use it in the gateway, Catalog, Basket, Order and Payment.
  Delete the duplicated code in Catalog `Program.cs` and the gateway `Program.cs`.
- **Basket and Order take the user ID from the token**:
  - add `[Authorize]` on `BasketController` and `OrdersController`;
  - add an `ICurrentUser` helper that reads the `sub` claim;
  - routes become `/api/basket` (me) and `/api/orders/mine`;
  - `GetById` and `Cancel` check ownership (or the Admin role);
  - drop `UserId` from the command bodies.
  Frontend `api/basket.ts` and `api/order.ts` change to match.
- **Server-side pricing**:
  - basket input becomes `{productId, quantity}` only;
  - Basket fetches the name, price and stock from Catalog (a typed HttpClient to `GET /api/products/{id}`, with a short Redis cache) when items are added or the basket is updated, and again at checkout;
  - `ProductPriceChangedConsumer` keeps cached carts in sync.
- **Secrets**:
  - remove the keys and passwords from every `appsettings*.json`, using placeholders plus `dotnet user-secrets` for local dev;
  - compose reads everything from `.env`, and `.env.example` lists every variable;
  - `.gitignore` covers `.env`;
  - the admin seed requires `AdminSettings` outside the Testing environment (fail fast instead of `null!`).
  - **Manual step for the user:** rotate the JWT key, SA password, and admin password. Explicitly change the existing admin account's password: setting `AdminSettings:Password` only sets the password when the account is first created and does not update an existing account. The old values stay in git history, so optionally purge them with git-filter-repo.
- **Errors**:
  - `ExceptionMiddleware` returns RFC 7807 ProblemDetails, generic for 500s, and logs the full detail on the server;
  - add an `UnauthorizedException` (401) and a `ConflictException` (409) to `FStore.Common/Exceptions`;
  - Login throws 401, and Register throws `AppException` (400).
- **Refresh tokens (Identity)**:
  - add a `RefreshToken` entity (hashed, rotating, with reuse detection) and a migration;
  - Login sets an httpOnly, Secure, SameSite=Strict cookie scoped to `/identity/api/auth`;
  - add `POST /refresh` and `POST /logout`;
  - the access token is returned in the body and kept **in memory** on the frontend.
  - Frontend: `AuthContext` keeps the token in state, a silent refresh runs on load, and the axios 401 interceptor tries one refresh and queues requests while it runs. Remove the localStorage usage. CORS is already `AllowCredentials`.
- Gateway: rate limiting (`AddRateLimiter`) on `/identity/api/auth/*`. Add security headers in `nginx.conf`.

## Phase 3: Reliability and shared code
- **Transactional outbox**:
  - use `MassTransit.EntityFrameworkCore` 8.x: `AddEntityFrameworkOutbox<TDbContext>` with SQL Server and `UseBusOutbox()` in Catalog, Order and Payment;
  - add `UseEntityFrameworkOutbox<TDbContext>()` to each relevant receive endpoint, using that service's DbContext, to enable consumer inbox deduplication and transactional consumer publications; `UseBusOutbox()` covers application-side publishing;
  - add the outbox tables via migrations;
  - the receive-endpoint outbox middleware provides inbox deduplication by MessageId.
  - Basket stays on Redis, so reorder checkout: publish first, then delete the cart (keep today's order). Make Order's `BasketCheckoutConsumer` idempotent with a `CheckoutId` (Guid) on the event and a unique index on `Orders.CheckoutId`.
- **Payment**: add an `IPaymentGateway` interface with the `MockPaymentGateway` implementation (the current rule). Add a unique index on `PaymentRecords.OrderId`, and skip orders already processed.
- **Retry and DLQ**: `cfg.UseMessageRetry(r => r.Exponential(...))` plus delayed redelivery in the shared bus config.
- **Shared MassTransit setup**:
  - add `FStore.EventBus/MassTransitExtensions.AddFStoreMessaging(config, env, consumersAssembly, configureOutbox?)` to replace the five copy-pasted blocks;
  - move `ValidationBehavior` (duplicated in Catalog and Order) into `FStore.Common`, and register it in Basket too.
- **Health checks**: `/health/live` and `/health/ready` (SQL, Redis, RabbitMQ) on every service. Add compose `healthcheck`s and make the gateway `depends_on: service_healthy`.
- **Observability**: Serilog structured logging plus OpenTelemetry tracing across HTTP and MassTransit, so you can follow a checkout from end to end. Export by OTLP (optional Seq or Jaeger container in compose).
- Migrations at startup: keep them for now, but guard them with a config flag (`Database:MigrateOnStartup`).

## Phase 4: CI, tests, frontend, docs
- **CI**: `dotnet restore/build/test FStore.slnx` (one step, with a TRX test report). Remove the debug steps and pass the `Jwt__*` env vars. Run the docker job only on master pushes, after the tests pass (`needs: build-and-test`). Add `npm run lint` and `npm run build`. Add a production compose file (`docker-compose.prod.yml`) that uses GHCR images, plus a build arg or nginx runtime config for the API URL.
- **Tests**:
  - add a `tests/FStore.Payment.UnitTests` project;
  - Catalog consumer tests for reserve and release (with InMemory DB, as in `tests/FStore.Catalog.UnitTests/TestHelpers/InMemoryDbContextFactory.cs`);
  - Basket and Order auth/ownership integration tests (reuse `tests/FStore.Catalog.IntegrationTests/Auth/TestAuthHandler.cs`);
  - a saga test with the MassTransit test harness covering checkout to Paid, and payment declined to Cancelled with stock released and the cart restored;
  - Identity refresh-token tests.
- **Frontend**:
  - a `ProtectedRoute` / `AdminRoute` in `App.tsx` for /cart, /checkout, /orders and /admin;
  - remove the stray `\` on the admin create route;
  - basket mutations send only `{productId, quantity}` (the server merges them, which removes the client-side read-modify-write race);
  - update the tests in `features/**.test.tsx`.
- **README**: accurate saga diagram (with Catalog stock), auth/session flow, env var table, prod deploy steps. Remove the OpenAPI-at-gateway claim, or add Scalar in the gateway for development.

## Phase 5: UI upgrade
Spec: `context/feature-specs/08-ui-polish.md` (from the user's design-system board). A new look for the frontend, plus one small Catalog change so products can show pictures.
- **Catalog images (backend first):** add an optional `ImageUrl` to `Product` (one EF migration in its own unit, then command/DTO/validator changes). The admin pastes a URL. No upload or storage yet.
- **Design tokens and base styles**: warm background, black primary buttons with the red accent, Inter font (`@fontsource/inter`), type scale, radii, focus states. Theme Bootstrap through CSS variables and keep react-bootstrap.
- **Shared UI**: restyled header (keep the `fa-shop` icon and wordmark), breadcrumbs, buttons, inputs, badges, order status badges.
- **Product pages**: image product cards with an overlaid add-to-cart button, category filter pills, restyled price slider and product detail.
- **Remaining pages**: cart, checkout, orders, login/register and the admin pages get the same look (white panels for forms and tables on the warm background).
- **Not in this phase**: sale/NEW/rating badges, colour/size selectors, wishlist, image upload, dark mode.
- **Docs**: update `ui-context.md`, `architecture.md` and `progress-tracker.md`.

## Phase 6: Seed data, media and launch hardening
One feature unit at a time, each with its own spec in `context/feature-specs/` (09 onwards). Backend, gateway, frontend and EF migrations stay in separate units.
- **Seed data and images** (spec 09):
  - a dev/demo seed in Catalog: categories and about 20 products, only outside Production and never overwriting existing data;
  - product images: keep the admin-pasted `ImageUrl` for now, or add upload to object storage (MinIO/R2) with an admin upload endpoint (decide in the spec);
  - narrow the CSP `img-src` from `https:` to an allow-list of image hosts.
- **Order pricing hole:** `POST /api/orders` still takes `unitPrice` from the client. Restrict it to `AdminOnly`, remove it, or price the items from Catalog.
- **Configurable CORS:** replace the hard-coded gateway origins (`localhost`, `https://fstore.com`) with a config list, so the production domain needs no code change. Settle the production domain, API base URL and the same-site cookie rule.
- **Basket failure mode:** Basket has no outbox, so with RabbitMQ down checkout returns 504 but an order can still appear later. Fail faster or report it differently.
- **Refresh token cleanup:** a scheduled job that deletes expired and revoked `RefreshTokens`.
- **Manual steps for the user:** rotate the JWT key, the SQL `sa` password and the admin password (see `progress-tracker.md` → Session Notes), and decide whether to purge old secrets from git history.
- **Deferred checks:** the browser pass at 360/768/1440px, the Docker UI checkout, and the `_error` queue runbook against a real broker.
- **Docs:** update `project-overview.md` (product images are no longer out of scope), `deployment.md` (new: VPS, domain, TLS, backups, rollback), `api-reference.md` (new: endpoints, roles, events) and a `backlog.md` that collects the open questions.

## Phase 7: Storefront and admin features
Ordered by value; each is its own spec and unit.
1. **Admin order management:** list, ship and deliver endpoints (Order service, `AdminOnly`) plus an admin orders page. Orders can't leave `Paid` today because `MarkAsShipped` is domain-only. Expose `OrderDto.CancellationReason` here.
2. **Product detail:** an image gallery and a low-stock indicator.
3. **Catalog browsing:** sorting (price, newest, name) and an optional sale price (uses the existing `--state-sale` token). New and rating badges need Catalog data first.
4. **Site polish:** a 404 page, a clearer empty-cart state, and page titles and meta tags for SEO.
5. **Order emails:** a confirmation email driven by the existing saga events, behind an `IEmailSender` interface.
6. **Real payment provider:** swap in behind `IPaymentGateway`. Still out of scope until the user decides.

## Phase 8: User and role management
Today there are two fixed roles (`Customer`, `Admin` in `UserRoles` / `AuthPolicies`), and every admin can do everything. This phase lets an admin manage users, assign roles, and gate admin features by role. Each bullet group is its own spec and unit (Identity, BuildingBlocks, gateway, Catalog/Order, frontend and EF migrations stay separate).
1. **Roles and permissions model (Identity):**
   - add a `Vendor` role (`UserRoles.Vendor`, `AuthPolicies.VendorRole`) and seed it with the other roles;
   - a user can hold several roles; the JWT carries all of them in the `role` claim;
   - define a small fixed permission set (for example `products.edit`, `orders.manage`, `users.manage`) and map roles to permissions in code. Admin has all, Vendor gets `products.edit` for **their own** products, Customer has none. Custom per-user permission grants are **not** in this phase (decide in the spec if they are needed);
   - new policies in `AuthPolicies`: `VendorOrAdmin`, plus one per permission, registered through `AddFStoreJwtAuth` so every service and the gateway share them.
2. **User management API (Identity, `AdminOnly`):**
   - `GET /api/users` (paged, search by email/name, filter by role), `GET /api/users/{id}`;
   - `PUT /api/users/{id}/roles` to set roles, and `POST /api/users/{id}/lock` / `unlock` to disable an account;
   - guard rails: an admin cannot remove their own Admin role or lock themselves, and the last Admin cannot be demoted (throw `ConflictException`);
   - the acting user is checked against the Identity store, not the token: before applying a role change, lock or unlock (including changes to their own roles), the handler reads the actor's current account and requires it to exist, be unlocked and hold `Admin`; otherwise nothing is written (403, or 401 if locked). The JWT `Admin` claim alone never authorizes these changes, because a demoted admin's token stays valid until it expires;
   - when roles change or an account is locked, revoke that user's refresh tokens in the same transaction, and order login and refresh against these writes per user (the same exclusive row lock on the user), so a replacement refresh token (`RefreshCommandHandler` and `RotateAsync`, and login) is committed only if the account is not locked or demoted at the commit point, and a committed lock or demotion is never followed by a new token issued from the old state;
   - the change takes effect when the access token expires: at most `AccessTokenMinutes` plus the validator's 30-second clock skew (`ClockSkew` in `AddFStoreJwtAuth`, left as is).
3. **Vendor ownership (Catalog):**
   - add `OwnerId` (the vendor's user ID) to `Product`, with one EF migration in its own unit; existing products stay unowned (Admin-managed);
   - create sets `OwnerId` from the token's `sub`; update and delete allow Admin, or a Vendor only when `OwnerId` matches (otherwise 403);
   - vendor list endpoint `GET /api/products/mine`. Product edits by a Vendor do not touch other vendors' products or categories.
4. **Gateway:** route policies for the user-management routes (`AdminOnly`) and for the catalog write route (`VendorOrAdmin`, with the service enforcing ownership). Service-side checks stay the source of truth, as in Phase 2.
5. **Admin panel (frontend):**
   - `/admin/users`: table with search, role filter and pagination; a role editor (checkboxes or multi-select) and lock/unlock, with a confirmation and clear error messages for the guard rails above;
   - `AdminRoute` keeps `/admin/users` and order management Admin-only; a new `VendorRoute` lets Vendors reach the product pages, which show only their own products;
   - the header shows admin or vendor links based on the roles in the in-memory token;
   - follow the spec 08 design tokens; no new colours.
6. **Becoming a vendor:** an admin assigns the role (no self-service in this phase). A "request vendor access" flow with approval is deferred; record it in `backlog.md`.
7. **Tests and docs:** unit tests for role assignment and the guard rails, integration tests for vendor ownership (own product 200, other vendor's product 403, Admin 200) and for locked users being unable to refresh, and frontend tests for the users page and route guards. Update `api-reference.md` (new endpoints, roles, permissions), `architecture.md`, `ui-context.md` and `progress-tracker.md`.

## Critical files
`src/Gateways/FStore.ApiGateway/{Program.cs,appsettings.json}`, `docker-compose.yml`, `.env.example`,
`src/BuildingBlocks/FStore.Common/**`, `src/BuildingBlocks/FStore.EventBus/**`,
`src/Services/*/FStore.*.Api/Program.cs`, `src/Services/Basket/**` (controller, commands, repo),
`src/Services/Order/FStore.Order.{Domain,Application}/**`, `src/Services/Catalog/FStore.Catalog.{Domain,Application,Infrastructure}/**`,
`src/Services/Payment/**`, `src/Services/Identity/**` (JwtOptions, TokenService, AuthController, new RefreshToken),
`src/Apps/FStore.Web/src/{api,features/auth,App.tsx}`, `.github/workflows/ci.yml`, `README.md`.

## Verification (run at each phase boundary)
- Every phase: `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass. Also run `npm run lint && npm run test -- --run && npm run build` in `src/Apps/FStore.Web` when frontend code changes.
- **Phase 1 — checkout:** through the gateway (5000), verify catalog GET works without a token, then run a successful checkout and confirm the order reaches `Paid` with stock decremented. An order over $10,000 should end as `Cancelled`, with stock restored and the cart repopulated.
- **Phase 2 — security:** confirm a tampered price is ignored; another user's token gets 403/404 on your order or basket; and the refresh cookie survives a page reload. Run `git grep` to check for secrets in the working tree.
- **Phase 3 — reliability:** verify `/health/live` and `/health/ready` on every service and confirm containers report healthy with `docker compose ps`. Check the RabbitMQ UI (15672) for messages left in `_error` queues.
- **Phase 5 — UI upgrade:** `dotnet build`/`dotnet test` and the frontend lint, test and build pass. A product created with an image URL shows its picture, a broken URL shows the placeholder, and a full checkout through the restyled UI still reaches `Paid`. Pages are checked at 360, 768 and 1440px, and the colour grep in spec 08 finds no hard-coded hex.
- **Phase 6 — launch hardening:** a fresh stack shows seeded products with images; a client-supplied price on `POST /api/orders` is rejected or ignored; the gateway accepts a configured production origin and rejects others; no expired refresh tokens remain after the cleanup job runs; `git grep` still finds no secrets.
- **Phase 7 — features:** an admin can move a `Paid` order to `Shipped` and `Delivered` and the customer sees the new status; sorting changes the product order; unknown routes show the 404 page; each feature ships with unit tests and the frontend lint, test and build pass.
- **Phase 8 — roles:** an admin can list users, give a user the `Vendor` role and lock an account; the vendor can create and edit their own products but gets 403 on another vendor's product and on `/admin/users`; a customer can do neither; demoting or locking yourself, or the last Admin, is rejected; a locked or demoted user loses access within one access-token lifetime (plus the 30-second clock skew) and cannot refresh; build, tests, lint and frontend build pass.
- **Phase 4 — delivery:** verify the CI workflow runs the build, test, lint, and frontend build checks, and that the production compose configuration uses the published images and intended API URL.
