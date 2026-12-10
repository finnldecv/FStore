# Architecture Context

## Stack

| Layer          | Technology                                              | Role                                                                     |
| -------------- | ------------------------------------------------------- | ------------------------------------------------------------------------ |
| Backend        | .NET 10, ASP.NET Core controllers                       | One API per bounded context (Catalog, Basket, Order, Payment, Identity)  |
| App structure  | Clean Architecture + CQRS (MediatR **11.x**), FluentValidation | Api → Application → Domain / Infrastructure; one feature folder per use case |
| Gateway        | YARP reverse proxy                                      | Single entry point: routing, JWT validation, route policies, CORS, rate limiting |
| Messaging      | RabbitMQ + MassTransit **8.x**                          | Choreography saga, EF transactional outbox/inbox, retry, DLQ           |
| Auth           | ASP.NET Core Identity + JWT (HMAC-SHA256)               | Access token (15 min) and rotating refresh token in an httpOnly cookie  |
| Relational DB  | SQL Server 2022 + EF Core 10                            | Catalog, Order, Payment and Identity data (one database per service)    |
| Cache / cart   | Redis 7 (StackExchange.Redis)                           | Shopping carts (7-day TTL), product-to-users index, short product cache |
| Frontend       | React 19, Vite, TypeScript, TanStack Query, axios, React Router 7 | Storefront and admin UI                                         |
| UI kit         | Bootstrap 5 + react-bootstrap, FontAwesome              | Components and icons (see `ui-context.md`)                              |
| Observability  | Serilog + OpenTelemetry (OTLP)                          | Structured logs and traces across HTTP and the bus                      |
| Testing        | xUnit, AwesomeAssertions, NSubstitute, Testcontainers, Respawn, MassTransit test harness, Vitest + Testing Library | Unit, integration and saga tests |
| Delivery       | Docker Compose (dev + prod), GitHub Actions, GHCR       | Build, test, publish images, VPS deploy                                 |

> Pinned majors: MassTransit 8.x and MediatR 11.x. Later majors need a commercial license, so don't upgrade without a decision.

## System Boundaries

- `src/Gateways/FStore.ApiGateway`: the only public HTTP entry for APIs. Owns the route table (`/identity`, `/catalog`, `/basket`, `/order`), the authorisation policies (`anonymous`, `Authenticated`, `AdminOnly`, `CustomerOrAdmin`), CORS and rate limiting. Holds no business logic.
- `src/Services/Identity`: users, roles (`Customer`, `Admin`), password checks, access and refresh tokens, and the admin seed. It is the only service that issues tokens.
- `src/Services/Catalog`: products, categories, prices and **stock**. Reserves and releases stock in response to order events. Publishes price-change and product-deleted events.
- `src/Services/Basket`: one cart per user in Redis, always the caller's own (`/api/basket`, user from the token). Prices, names and stock come from Catalog, never from the client: a typed `ICatalogClient` (in `Basket.Infrastructure`, next to `IBasketRepository`) calls `GET /api/products/{id}` at `Services:Catalog:BaseUrl` with a 3 s timeout and a 60 s Redis cache, and checkout bypasses the cache. A Catalog failure is a 503 and never leaves a cart with unknown prices. Starts checkout. Restores the cart when an order is cancelled.
- `src/Services/Order`: the order aggregate and its status lifecycle. Reacts to the stock and payment events and publishes the confirm and cancel events. Its email contact lookup calls Identity over HTTPS with a trusted host certificate and a short-lived service token.
- `src/Services/Payment`: charges through `IPaymentGateway` (`MockPaymentGateway` for now). One payment record per order.
- `src/BuildingBlocks/FStore.Common`: shared exceptions, ProblemDetails middleware, `ValidationBehavior<,>` (registered with `AddValidationBehavior()` in the Catalog, Basket and Order `AddApplication`; a failed validator throws `ValidationException`, mapped to 400), JWT auth extension (`AddFStoreJwtAuth`), `ICurrentUser`, health (`AddFStoreHealthChecks`, `MapFStoreHealth`), observability (`AddFStoreObservability`), the `Database:MigrateOnStartup` option, paging models.
- `src/BuildingBlocks/FStore.EventBus`: integration event contracts, `IEventBus`, the shared MassTransit setup (`AddFStoreMessaging`, `AddFStoreOutbox`) and the retry policy.
- `src/Apps/FStore.Web`: the React storefront and admin UI, served by nginx in production. Calls only the gateway.
- `tests/`: unit and integration test projects, one pair per service.

## Storage Model

- **SQL Server, one database per service**:
  - `FStore_Catalog`: products (with an optional `ImageUrl`, an http(s) URL up to 2048 characters, validated in the commands; no upload), categories and stock, with a `rowversion` concurrency token, an optional `SalePrice` (`decimal(18,2)`, positive, below `Price`, and limited to two fractional digits; cleared when the price drops to or below it), up to 4 extra gallery images in `ProductImages` (`ProductId`, `Url`, `SortOrder`; `ImageUrl` stays the primary image), and `StockReservations` (`OrderId`, `ProductId`, `Quantity`, `Status` Reserved/Released; unique on `(OrderId, ProductId)`), which records exactly what was reserved per order;
  - `FStore_Order`: orders, order items and status, with a unique `CheckoutId`;
  - `FStore_Payment`: payment records, with a unique `OrderId`;
  - `FStore_Identity`: users, roles, hashed refresh tokens and data-protection keys.
  - Catalog, Order and Payment also hold MassTransit outbox and inbox tables.
  - Schema changes go only through EF migrations. Applying them at startup is controlled by `Database:MigrateOnStartup`.
- **Redis** (Basket): one cart per user, keyed by userId (TTL 7 days), plus the `product:{id}:users` sets for price and delete fan-out, `basket:restored:{orderId}` guard keys (7-day TTL, `SET NX`) that make the cart restore after a cancellation idempotent, and `basket:checkout:{userId}`, the user's checkout attempt (a hash: `fingerprint`, `checkoutId`, `state`, `items`). A Lua script creates or reads it atomically: the same cart, address and notes reuse the `CheckoutId`, a changed checkout is rejected (409) while the attempt is `InFlight`, and an `InFlight` attempt has no expiry. Basket's `OrderCreatedConsumer` marks it `Resolved` (matched by user and item list, since the event has no `CheckoutId`), and a resolved attempt is kept 7 days and replaced by the next checkout. Also `catalog:product:{id}` (60 s TTL): the name, price and stock fetched from Catalog, dropped when Basket consumes a price-change or product-deleted event.
- **RabbitMQ**: integration events only. Nothing lives here permanently. Failed messages go to `_error` queues.
- **Browser**: no tokens in `localStorage`. The access token is kept in memory. The refresh token lives in an httpOnly, Secure, SameSite=Strict cookie scoped to `/identity/api/auth`.
- **Secrets**: `.env` on the host (Compose) and `dotnet user-secrets` locally. Never in `appsettings*.json` or git.

## Auth and Access Model

- Users register and log in through Identity. Every new user gets the `Customer` role. An `Admin` is seeded from `AdminSettings` (required outside `Testing`).
- **Tokens:**
  - The access token is a JWT with the claims `sub`, `name`, `email`, `role`, `jti` and `iat`. Its config lives in the `Jwt:{Issuer,Audience,SigningKeyBase64,AccessTokenMinutes}` section, the same in every service.
  - The refresh token is opaque (32 random bytes, Base64Url) and only its SHA-256 hash is stored, in `RefreshTokens` (`Id`, `UserId`, `TokenHash` unique, `FamilyId`, `ExpiresAt`, `CreatedAt`, `CreatedByIp`, `UsedAt`, `RevokedAt`, `ReplacedByTokenId`; index on `(UserId, FamilyId)`). Lifetime: `Jwt:RefreshTokenDays` (7).
  - **Flow:** `POST /identity/api/auth/login` returns `{ accessToken, expiresAt, user }` and sets the cookie `fstore_refresh` (`HttpOnly; Secure; SameSite=Strict; Path=/identity/api/auth; Max-Age`). `Jwt:RefreshCookieSecure` may be false for plain-HTTP local runs only. `POST /refresh` (cookie only) prepares the user session before rotating in one transaction and atomically claims the old row. Reuse of a used token within 10 seconds returns 409 without revoking the family; after that window, or for any revoked token, its whole family is revoked and the request answers 401. `POST /logout` revokes the family, clears the cookie and answers 204. A deleted or locked-out user cannot refresh. A confirmed 401 refresh failure also clears the cookie (the controller writes that response itself, because `ExceptionMiddleware` clears response headers).
  - **Access JWTs are stateless:** logout and reuse detection stop refreshing but already-issued JWTs stay valid until `exp` (15 min max). No per-request session lookup.
  - The web app and the API must be **same-site** for the `SameSite=Strict` cookie to be sent. Expired tokens are not cleaned up yet (Phase 3).
- Auth is enforced in **two layers**:
  - The **gateway** applies per-route policies:
    - identity: anonymous;
    - catalog GET: anonymous;
    - catalog writes: `AdminOnly`;
    - basket and order: `Authenticated`.
  - **Each service** also validates the JWT (`AddFStoreJwtAuth`) and authorises its own endpoints.
- **Ownership**: Basket and Order always take the user ID from the `sub` claim through `ICurrentUser`, never from the route or body. An order can be read or cancelled only by its owner or by an `Admin`. Someone else's order answers **404**, never 403, so an ID can't be probed. Routes: `/api/basket` (get, delete), `PUT /api/basket/items`, `POST /api/basket/checkout`, `/api/orders/mine`, `/api/orders/{id}`. The saga (message consumers) is not user-facing and passes no requester.
- **Errors**: `ExceptionMiddleware` returns `application/problem+json` (`status`, `title`, `detail`, `traceId`, plus an `error` field kept for older clients). Known exceptions map to 400/401/404/409/503. Anything else is a generic 500, and the full exception is only in the server log under the same `traceId`.
- **Rate limiting (gateway, per client IP, fixed 1-minute window, 429 + `Retry-After`):** login and register 10 each (`RateLimiting:AuthPerMinute`), refresh 30 (`RefreshPerMinute`), everything else 300 (`GlobalPerMinute`). The client IP honours `X-Forwarded-For` only from `ForwardedHeaders:KnownProxies` / `KnownNetworks` (compose: `TRUSTED_PROXY_NETWORK`); with none configured the header is ignored so it can't be spoofed.
- **Web server headers (nginx):** CSP (`default-src 'self'`, `connect-src` with `API_ORIGIN`, `img-src 'self' data:` plus `IMAGE_ORIGINS` (or `https:` when it is empty), `frame-ancestors 'none'`), `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, HSTS (only effective behind TLS). Set through a snippet included in every location, because nginx drops inherited `add_header` when a location sets its own.
- Catalog writes (products and categories) need the `Admin` role.

## Reliability and Observability

- **Shared messaging setup:** every service calls `AddFStoreMessaging(config, env, serviceName, applicationAssembly, configureOutbox)` from `FStore.EventBus`. It registers the consumers of the Application assembly (and throws at startup if there are none), prefixes queue names with the service (`order-stock-reserved`), validates `ConnectionStrings:RabbitMq` at startup, and uses the in-memory transport when the environment is `Testing` (or `USE_IN_MEMORY_MASSTRANSIT=true`).
- **Transactional outbox and inbox (Catalog, Order, Payment):** `AddFStoreOutbox<TDbContext>()` wires the MassTransit EF outbox for SQL Server. Events published through `IEventBus` are stored with the business change in one `SaveChanges` and sent by the delivery service, so a crash or a broker outage cannot lose them. Receive endpoints use the inbox: a message with a `MessageId` that was already handled is skipped. Delivered rows are kept 7 days. Handlers must publish *before* the `SaveChanges` that commits the change. Basket (Redis) has no outbox: it publishes (bounded by `BasketCheckout:PublishTimeoutSeconds`, default 5; a timeout or broker failure is a 503 and the cart is kept), then deletes the cart. A retry of the same checkout reuses the `CheckoutId`, so Order's unique `CheckoutId` check still ends in one order.
- **Idempotency guards:** `Orders.CheckoutId` (unique, set from `BasketCheckoutEvent.CheckoutId`; an empty id is a legacy message and is not deduplicated) and `PaymentRecords.OrderId` (unique). The unique indexes stay the last line of defence if a message ever bypasses the inbox.
- **Retry and dead-letter:** every consumer endpoint retries 5 attempts in total with exponential backoff (200 ms up to 5 s). Validation, `NotFoundException`, `ConflictException`, `AppException` and `UnauthorizedException` are never retried. After the last attempt the message goes to `<queue>_error`. There is **no delayed redelivery** (it needs the RabbitMQ delayed-message plugin, which the compose broker does not have).
- **Health:** every API exposes `/health/live` (process only) and `/health/ready` (SQL Server through the DbContext, Redis for Basket, the MassTransit bus for services with consumers; 503 when degraded or unhealthy). Both are anonymous and are not routed through the gateway. Compose healthchecks call `/health/ready` through bash `/dev/tcp` (the runtime image has no curl), and the gateway waits for its services with `service_healthy`.
- **Logs and traces:** Serilog structured logs (readable text in Development, compact JSON elsewhere) carry `Service` and `TraceId`. OpenTelemetry traces ASP.NET Core, `HttpClient`, EF Core and the `MassTransit` source, and the trace context travels in the message headers, so one checkout is one trace across the gateway, Basket, Order, Catalog and Payment. Export is OTLP and happens only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. The optional Seq container is the compose profile `observability`. Never log tokens, passwords or full payment data.
- **Effective price and sort (spec 11):** what a shopper pays is `SalePrice ?? Price` (`Product.EffectivePrice`). Basket's `CatalogProduct.EffectivePrice` is used at add, update and checkout (checkout bypasses the cache), so Order totals follow the sale. `ProductPriceChangedEvent` gained an additive `SalePrice` and is published when the price **or** the sale price changes; Basket sets the cart line to `SalePrice ?? NewPrice`. `GET /api/products?sortBy=newest|name|priceAsc|priceDesc` (default `newest`, by `CreatedAt` descending) sorts before paging, price sorts use the effective price, and `Id` is the tie-breaker so pages are stable. An unknown value is a 400. `ProductDto` adds `salePrice`, `imageUrls` (primary first) and `createdAt`. `PUT /api/products/{id}` replaces the sale price and the extra images (null clears the sale).
- **Catalog start-up and images:** Catalog migrates (`MigrateIfEnabledAsync`), then runs the optional demo seed. `Seed:DemoData:{Enabled,ImageBaseUrl}` (`SEED_DEMO_DATA`, dev compose only) fills an empty catalogue (both `Categories` and `Products` empty) with 4 categories and 20 products in one `SaveChanges`, through the DbContext (no MediatR, no events). It is a start-up error when enabled in Production, and skips any catalogue that already has data. `ProductImages:AllowedOrigins` (`IMAGE_ORIGINS`, origins separated by spaces or commas) limits where a product `ImageUrl` may point: `ImageUrlRules` rejects other hosts on create and update ("Image URL host is not allowed."); empty means any host. Stored URLs are not re-checked. The same variable feeds the web CSP `img-src` (below), so the browser and Catalog agree. Both options are validated on start.
- **Migrations:** `Database:MigrateOnStartup` (default `true`, `DATABASE_MIGRATE_ON_STARTUP` in Compose; a non-boolean value stops the app at startup) controls whether a service migrates its database when it starts.

## CI/CD and Production Deployment

- **CI (`.github/workflows/ci.yml`):** the `build-and-test` job (every push and PR) restores, builds and tests `FStore.slnx` once in Release, uploads the TRX files as the `test-results` artifact, then runs frontend `npm ci`, `npm run lint`, `npm run test -- --run` and `npm run build`. A throw-away `Jwt__*` is generated per run. Runs of the same ref cancel each other (`concurrency`).
- **Images:** the `docker` job needs `build-and-test` and runs only on pushes to `master`. A matrix builds and pushes `catalog-api`, `basket-api`, `order-api`, `identity-api`, `payment-api`, `apigateway` and `web` to `ghcr.io/<repository owner, lower-case>/fstore-<name>`, tagged with the commit SHA and `latest`. Pull requests build no images.
- **Production compose (`docker-compose.prod.yml`):** the same services, env wiring, healthchecks and `service_healthy` ordering as `docker-compose.yml`, but `image:` (`GHCR_OWNER`, `IMAGE_TAG`) instead of `build:`, `ASPNETCORE_ENVIRONMENT=Production` and `restart: unless-stopped`. Only the web (`WEB_PORT`, default 5173) and gateway (`GATEWAY_PORT`, default 5000) ports are published; SQL Server, Redis, RabbitMQ and the APIs are internal. A TLS-terminating proxy is assumed in front.
- **Runtime API URL:** the web container takes `API_ORIGIN` (compose: `PUBLIC_API_ORIGIN`, required in the prod file). nginx serves `/config.js` (`window.__APP_CONFIG__ = { apiOrigin }`, `no-store`, loaded by `index.html`) and puts the same value in the CSP `connect-src`, so one image works on any domain. `public/config.js` is the empty dev stand-in. The frontend reads it in `src/api/config.ts` (`window.__APP_CONFIG__.apiOrigin`, then build-time `VITE_API_BASE_URL`, then `http://localhost:5000`); `api/client.ts` and `api/session.ts` both use it.
- **Frontend routes:** public `/`, `/products/:id`, `/login`, `/register`; signed-in (`ProtectedRoute`) `/cart`, `/checkout`, `/checkout/success`, `/orders`, `/orders/:id`; Admin (`AdminRoute`) `/admin/products`, `/admin/products/create`, `/admin/products/edit/:id`. The guards are UX only; the gateway enforces the policies.
- **Tests across services:** `FStore.Saga.IntegrationTests` runs the real consumers of Order, Catalog, Payment and Basket on the MassTransit test harness (in-memory transport and databases): success to `Paid`, payment decline, stock failure and a duplicate `CheckoutId`. `FStore.ApiGateway.IntegrationTests` runs the real gateway against a stub backend: route policies and the 429.

## Invariants

1. A service owns its own data. No service reads another service's database, and data crosses boundaries only through integration events or the owning service's API.
2. Prices, product names and stock are decided by the server (Catalog). Client-supplied prices are never trusted or stored.
3. The user identity in Basket and Order always comes from the validated token's `sub` claim. User ids in routes or bodies are never used for authorisation.
4. Every integration event goes through the outbox in services with a relational database, and every consumer is idempotent: it is safe to redeliver.
5. Stock reservation is all or nothing per order, and every cancellation after a reservation releases exactly what was reserved.
6. Order status changes only through domain methods on `OrderEntity`. The allowed transitions:
   - `Pending` → `StockReserved` → `Paid` → `Shipped` → `Delivered`;
   - `Confirmed` (int 1) is a legacy value no longer set by the saga: existing rows are treated as `Paid` and can still ship;
   - an admin moves an order forward with `POST /api/orders/{id}/ship` (`Paid` to `Shipped`) and `/deliver` (`Shipped` to `Delivered`). A transition the state machine does not allow is `InvalidOrderTransitionException` in the domain and a 409 from the handler, never a 500; a repeat is a 409 too. `OrderEntity.Status` is an EF concurrency token, so two admins acting at once get one success and one 409, and one event;
   - `Cancelled` is reachable from any status before `Shipped` (system: stock failure from `Pending`, payment decline from `StockReserved`; user: any status before `Shipped`);
   - the enum is stored as an int and is never renumbered (`StockReserved` = 5, `Paid` = 6).
7. No secrets, keys or passwords in source control. Config without a required secret fails fast at startup.
8. Error responses are ProblemDetails and never include stack traces or exception chains.
9. Request handlers do not wait on the saga. Checkout returns `202`/`200` straight away, and the status is read from Order.

## Order fulfilment and emails (spec 12)

- **Events:** `OrderShippedEvent` and `OrderDeliveredEvent` (`OrderId`, `UserId`, `OccurredAt`, additive) are published by the Ship and Deliver handlers through the outbox, before the `SaveChanges` that commits the status.
- **Notification consumers** live in the Order service (`Consumers/Email`), each on its own queue (`order-order-paid-email`, `order-order-shipped-email`, `order-order-delivered-email`, `order-order-cancelled-email`), separate from the saga consumers. "Paid" listens to `PaymentProcessedEvent` (successful only) and waits, through the shared retry policy, until the saga has saved `Paid`; the others listen to the order events. A broken mail server fills their `_error` queues and never changes an order.
- **Sending:** `OrderEmailNotifier` loads the order, asks Identity for the address (`IUserDirectory`, typed client, 3 s timeout), builds a plain-text and HTML message (`OrderEmailTemplates`, user text HTML-encoded) and calls `IEmailSender`. `SmtpEmailSender` is used when `Email:Enabled` is true, `LoggingEmailSender` otherwise (default, also in tests). An unknown user is skipped with a warning; Identity being down is retried.
- **At-least-once:** `EmailLog` (`OrderId`, `Kind`, unique) is written after the relay accepts a message and suppresses later redeliveries. SMTP and SQL cannot commit together, so a failure between "relay accepted" and the row (or two overlapping deliveries) can send a duplicate. That window is accepted.
- **Service-to-service auth:** Identity's `GET /api/internal/users/{id}/contact` accepts only the `Service` role (policy `ServiceOnly`). Order calls it with a two-minute token from `IServiceTokenProvider` (`FStore.Common`), signed with the shared JWT key, so there is no extra secret. Identity only issues Customer and Admin roles, so no user token can reach it. It is routed through the gateway like the rest of Identity but needs that token.
- `Orders.UpdatedAt` is stored (migration `AddOrderUpdatedAt`; it was ignored by the model before), and `EmailLogs` is its own migration (`AddEmailLog`).

## Launch hardening (spec 10)

- **No client-priced orders:** `POST /api/orders` does not exist. Orders are created only by Order's `BasketCheckoutConsumer`, with prices Basket fetched from Catalog.
- **CORS:** the gateway's `Frontend` policy reads `Cors:AllowedOrigins` (`CORS_ALLOWED_ORIGINS`, comma or space separated absolute http(s) origins, no path, no `*`). Development carries the localhost origins in `appsettings.Development.json`; any other environment (not `Testing`) with an empty or invalid list stops the app at start.
- **Refresh-token cleanup:** Identity's `RefreshTokenCleanupService` (hosted, options `RefreshTokenCleanup:{Enabled,IntervalMinutes,GraceDays}`, defaults true, 60, 1; off in `Testing` unless set) deletes rows with `ExpiresAt` older than the grace, in batches of 1,000. Revoked but unexpired rows stay for reuse detection. No index on `ExpiresAt`.
