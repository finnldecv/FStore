# Feature Spec 02: Security Update (access control, pricing, errors, secrets)

| | |
| --- | --- |
| **Status** | Implemented and verified (see `progress-tracker.md`). Open questions 1–3 were implemented on the stated assumptions, awaiting confirmation |
| **Phase** | Phase 2: Security, part 1 of 2 (`docs/project-plan.md`). Part 2 is `03-session-update.md` |
| **Boundaries touched** | `FStore.Common`, ApiGateway, Identity (error handling only), Catalog, Basket, Order, Payment, `FStore.Web` (API shapes only), `docker-compose.yml`, `.env.example` |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `context/feature-specs/01-saga-update.md` |

---

## 1. Problem

The Phase 1 saga makes checkout work, but the system is not safe to expose:

- **No auth on Basket and Order (IDOR).** Any caller can read, change or check out any `userId`'s basket, and
  read or cancel any user's order.
- **The server trusts client prices.** The basket accepts `name`, `price` and `stock` from the request body, so a
  tampered request can buy anything for $0.01.
- **Secrets are committed.** The JWT signing key, the SQL Server SA password and the admin password are in
  `appsettings*.json` and `docker-compose.yml`. The admin seed uses `null!` when `AdminSettings` is missing.
- **Errors leak internals.** `ExceptionMiddleware` returns exception chains. Auth handlers throw a generic
  `Exception`, which becomes a 500 instead of a 401/400.
- **Auth code is duplicated.** JWT bearer setup and options validation are copy-pasted between Identity, Catalog and
  the gateway.

## 2. Goal

- Basket and Order identify the caller **only** from the validated token. No endpoint accepts a `userId` from the client.
- A user can only see and change their own basket and orders (an Admin can see all orders).
- The price, name and stock of every basket line come from Catalog, never from the client.
- No secret is committed. Compose and local dev read them from `.env` / user-secrets, and the app fails fast if one is missing.
- Errors are RFC 7807 `ProblemDetails`. A 500 is generic, and the full detail is only in the server log.

### Non-goals

- Refresh tokens, the in-memory access token, rate limiting and nginx headers: `03-session-update.md`.
- Transactional outbox/inbox, shared MassTransit setup, retry/DLQ, health checks, observability: Phase 3.
- `IPaymentGateway`, the Payment unique index and the saga test harness: Phase 3 and 4.
- Frontend `ProtectedRoute`/`AdminRoute`, the admin route typo fix and the README rewrite: Phase 4.
- Email verification, password reset, MFA and external login providers.
- Rotating the live secrets (a manual step, section 8).

### Prerequisites

- Phase 1 is done, including the **`Jwt:{Issuer,Audience,SigningKeyBase64,AccessTokenMinutes}`** standard across
  Identity, Catalog, the gateway, CI and compose. If it is not, do that first.
- The Phase 1 saga is committed, so the new Basket/Order changes don't mix with it.

## 3. Target Design

Auth is enforced at **both** the gateway and each service (decision from the plan). A request that bypasses the
gateway (service ports in dev) is still rejected by the service. The caller's ID is always the token's `sub` claim,
read through `ICurrentUser`. The login/refresh part of the flow is in `03-session-update.md`.

### 3.2 Server-side pricing

```mermaid
sequenceDiagram
    autonumber
    participant W as Web
    participant B as Basket
    participant C as Catalog
    participant R as Redis

    W->>B: PUT /api/basket/items { productId, quantity }
    B->>R: product:{id} cached? (short TTL)
    alt cache miss
        B->>C: GET /api/products/{id}
        C-->>B: name, price, stockQuantity
        B->>R: cache it
    end
    B->>B: reject if quantity > stock, merge line, price = Catalog price
    B-->>W: basket (server-priced)
    W->>B: POST /api/basket/checkout
    B->>C: re-fetch every product (bypass cache)
    B->>B: build BasketCheckoutEvent from fresh prices
    B-->>W: 202
```

## 4. Shared Auth (`src/BuildingBlocks/FStore.Common/Auth/`)

- `JwtAuthenticationExtensions.AddFStoreJwtAuth(this IServiceCollection, IConfiguration)`:
  - binds and validates `Jwt:*` (issuer, audience, `SigningKeyBase64` must be valid Base64 and decode to at least 32 bytes, `AccessTokenMinutes` > 0) and throws a clear error at startup if it is wrong;
  - registers JWT bearer with `ValidateIssuer/Audience/Lifetime/IssuerSigningKey = true` and a small `ClockSkew` (30 s);
  - registers the policies `Authenticated` and `AdminOnly`, and maps the role claim so `[Authorize(Roles = "Admin")]` works.
  The validation code is **moved** from Identity `Program.cs`, not rewritten.
- `ICurrentUser { Guid UserId { get; } bool IsAdmin { get; } }` and an `HttpContextCurrentUser` implementation.
  `UserId` reads the `sub` claim and throws `UnauthorizedException` if it is missing or not a Guid.
  Registered by `AddFStoreJwtAuth` (it needs `IHttpContextAccessor`).
- Used by the gateway, Catalog, Basket, Order and Payment. Identity **issues** tokens with the same options class
  and validates through the same extension.
- Delete the duplicated JWT code in the Catalog `Program.cs` and the gateway `Program.cs`.
- Reference rule (`architecture.md`): `FStore.Common` may be referenced by every service. It must not reference any service.

## 5. Service Changes

### 5.1 Basket: own cart only, server prices

**API (routes and bodies change)**

| Before | After | Notes |
| --- | --- | --- |
| `GET /api/basket/{userId}` | `GET /api/basket` | The caller's basket |
| `POST/PUT /api/basket` (body has `userId`, items with name, price, stock) | `PUT /api/basket/items` body `{ productId, quantity }` | Server merges and re-prices. Quantity `0` removes the line |
| `DELETE /api/basket/{userId}` | `DELETE /api/basket` | Clears the caller's basket |
| `POST /api/basket/checkout` (body has `userId`) | `POST /api/basket/checkout` body `{ shippingAddress, notes }` | `UserId` comes from the token |

- `[Authorize]` on `BasketController`. The commands lose their `UserId` property and take it from `ICurrentUser` in the controller (or the handler).
- Validators: `productId` not empty, `quantity` between 0 and a sane max (e.g. 99), `shippingAddress` required.

**Catalog lookup**
- New `ICatalogClient` in Basket.Application with a typed `HttpClient` implementation in Infrastructure:
  `GetProductAsync(Guid productId)` calls `GET {Catalog}/api/products/{id}` and returns `{ Id, Name, Price, StockQuantity }` (or `null` on 404).
  The base URL comes from `Services:Catalog:BaseUrl` (compose: `http://catalog-api:8080`).
- Redis cache `catalog:product:{id}` with a short TTL (60 s). `GetProductAsync(id, bypassCache: true)` skips it.
- Add handler: product missing → 404 `NotFoundException`. `quantity` > stock → 400 (`AppException`) naming the product and the available stock.
- Timeouts and failures: a 3 s timeout, no retry here (Phase 3 adds the policy). A Catalog failure returns 503, never a cart with unknown prices.

**Checkout**
- Re-fetch every line from Catalog with `bypassCache: true`, drop nothing silently: if a product is gone or out of stock the checkout is a 400 that lists the lines.
- Build `BasketCheckoutEvent` from the **fresh** name and price. The prices stored in the cart are never trusted.
- Publish first, then delete the cart (today's order; Phase 3 makes it safe).

**Price sync**
- `ProductPriceChangedConsumer` keeps cached carts correct (already registered in Phase 1) and also drops `catalog:product:{id}` so the next read sees the new price.
- `ProductDeletedConsumer` also drops that key.

### 5.2 Order: own orders only

| Before | After | Notes |
| --- | --- | --- |
| `GET /api/orders/user/{userId}` | `GET /api/orders/mine` | The caller's orders |
| `GET /api/orders/{id}` | unchanged route | 404 if it isn't the caller's (Admin: any) |
| `DELETE /api/orders/{id}` | unchanged route | 404 if it isn't the caller's (Admin: any) |
| `POST /api/orders` body `userId` | `UserId` removed | `UserId` from the token |
| Admin list / ship / deliver | `AdminOnly` | Unchanged routes |

- `[Authorize]` on `OrdersController`. Admin-only actions get `[Authorize(Policy = "AdminOnly")]`.
- Ownership check lives in the query/command handler, not the controller (Invariant: business rules in Application): load the order, and if `order.UserId != currentUser.UserId && !currentUser.IsAdmin` throw `NotFoundException`.
  Returning 404 (not 403) avoids confirming that another user's order ID exists. See Open Question 1.
- The consumers (`BasketCheckoutConsumer`, `PaymentProcessedConsumer`, …) are message-driven and don't use `ICurrentUser`. They stay unauthenticated.

### 5.3 Payment

- Use `AddFStoreJwtAuth`. Payment has no public endpoints today, so there is nothing to protect except any health or debug endpoint. If a controller exists, put `[Authorize(Policy = "AdminOnly")]` on it.
- Payment is **not** published at the gateway. Confirm that no gateway route reaches it.

### 5.4 Catalog

- Replace its own JWT code with `AddFStoreJwtAuth`.
- Reads (`GET /api/products...`) stay anonymous. Writes stay `AdminOnly`.
- `GET /api/products/{id}` must return `StockQuantity` (Basket needs it). It does today. Add a test so it can't be removed by accident.
- Basket's server-to-server call is anonymous because the read is public. If Catalog reads become private later, use a service token.

### 5.5 Gateway

- Use `AddFStoreJwtAuth`, delete the local JWT code.
- Policies per route (kept from Phase 1): identity `anonymous`; `catalog-read-route` anonymous; `catalog-write-route` `AdminOnly`; basket and order `Authenticated`.
- Forward `Authorization`. (Rate limiting and the cookie pass-through are in `03-session-update.md`.)

### 5.6 Identity: error handling only

- `Login` with a bad email or password throws `UnauthorizedException` (401), with one generic message for both cases (no user enumeration).
- `Register` with a duplicate email or a weak password throws `AppException` (400).

### 5.7 Errors (`FStore.Common`)

- New `UnauthorizedException` (401) and `ConflictException` (409) in `FStore.Common/Exceptions`, next to `AppException`/`NotFoundException`.
- `ExceptionMiddleware` rewrite:
  - writes `application/problem+json` (`type`, `title`, `status`, `detail`, `traceId`);
  - known exceptions map to their status with their own safe message; validation errors return `errors` per field (400);
  - **anything else is a 500 with the generic message** "An unexpected error occurred". It never includes the exception type, message, stack or inner exceptions;
  - logs the full exception (with the trace ID and request path) on the server at `Error`; 4xx at `Warning` or `Information`, without the stack.
- The `traceId` in the body matches the one in the log, so a user can quote it.

### 5.8 Secrets and config

- Remove the committed values from every `appsettings*.json` and `docker-compose.yml`:
  - `Jwt:SigningKeyBase64` → empty placeholder. The app **fails at startup** if it is empty or invalid;
  - SA password and every connection-string password;
  - `AdminSettings` email and password;
  - RabbitMQ credentials if they are not the broker default.
- **Local dev:** `dotnet user-secrets` for each service (documented in the README in Phase 4, and in `.env.example` comments now).
- **Docker:** `docker-compose.yml` reads **everything** from `.env` through `${VAR}` (use `${VAR:?message}` for required ones so compose stops early).
- `.env.example` lists every variable with a description and a safe example, and never a real secret. `.gitignore` covers `.env`.
- **Admin seed:** outside the `Testing` environment, `AdminSettings:Email` and `AdminSettings:Password` are required and validated (including the password policy). Missing → fail fast with a clear message, instead of `null!`.
  The seed only creates the admin when it doesn't exist. It does **not** change an existing admin's password (see section 8).
- CI sets the `Jwt__*` variables for tests (a throw-away key generated in the workflow, not a repo secret).

### 5.9 Frontend: follow the new API shapes

The routes and bodies above change, so the frontend changes with them. The token storage and refresh work is in `03-session-update.md`.

- **API modules:**
  - `api/basket.ts`: `getBasket()`, `setItem(productId, quantity)`, `clearBasket()`, `checkout({ shippingAddress, notes })`. No `userId`, no price, no name.
  - `api/order.ts`: `getMyOrders()` (`/api/orders/mine`), `getOrder(id)`, `cancelOrder(id)`.
- Update the cart/checkout/orders hooks and pages that passed a `userId` or sent prices, and the tests in `features/**.test.tsx`.
- CORS is already `AllowCredentials`. Confirm the allowed origin is the exact web origin (not `*`, which the browser rejects with credentials).

## 6. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Identity comes only from the token (`sub`); no `userId` in any client body or route | Removes the IDOR by construction instead of checking a client-supplied ID |
| D2 | One shared `AddFStoreJwtAuth` in `FStore.Common`, moved from Identity | One validated config and one behaviour. Fixes the Phase 1 `Jwt` vs `JwtSettings` class of bug |
| D3 | Auth at both the gateway and the services | Decision from the plan. A service reached directly is still protected |
| D4 | Basket calls Catalog over HTTP (typed client + short Redis cache), and checkout bypasses the cache | The cart needs name, price and stock now. A stale price must never reach an order |
| D5 | Order access to someone else's order returns 404, not 403 | Doesn't confirm that an ID exists |
| D6 | 500 responses are generic; details only in logs | No information leak. The `traceId` links the two |
| D7 | The app fails fast on missing secrets instead of using defaults | A deployment with a default or empty key is worse than one that doesn't start |

## 7. Open Questions (resolve before the unit that needs them)

1. **404 vs 403 for another user's order/basket** (D5). Plan says 403/404. This spec uses 404. Choose one. *Needed before U5.*
2. **Basket `quantity` rule when stock is short.** Reject with 400 (this spec), or clamp to the available stock and return a warning? *Needed before U4.*
3. **Admin-created accounts.** Registration always creates a customer. Confirm nobody can self-register as Admin, and the role is not accepted from the request body. (The spec assumes so.) *Needed before U1.*

## 8. Manual steps for the user (not code)

Do these after the code is deployed, because the old values stay valid until you change them:

1. **Rotate the JWT signing key.** Generate a new Base64 key (32+ bytes), put it in `.env`, and redeploy. All existing access tokens stop working (expected).
2. **Rotate the SQL Server SA password.** Change it in `.env`, and change it inside SQL Server too (`ALTER LOGIN sa WITH PASSWORD = ...`), or recreate the volume if the data is disposable.
3. **Change the existing admin account's password explicitly** (through Identity's change-password flow, or a one-off reset).
   Setting `AdminSettings:Password` only applies when the admin is **first created**. It does not update an existing account.
4. The old values remain in git history. Optionally purge them with `git filter-repo` and force-push (coordinate with anyone holding a clone). Treat the old values as compromised either way.

## 9. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | `FStore.Common`: `UnauthorizedException`, `ConflictException`, new `ExceptionMiddleware` (ProblemDetails, generic 500). Identity login → 401, register → 400 | Build + `FStore.Common`/Identity unit tests |
| U2 | `AddFStoreJwtAuth` + `ICurrentUser` in `FStore.Common`; switch Identity, Catalog and the gateway to it; delete the duplicated code | Build. Existing Catalog/Identity tests and integration tests still pass. Gateway starts with `Jwt:*` set |
| U3 | Secrets: strip `appsettings*.json` and compose, `.env.example`, `.gitignore`, admin seed fail-fast | `git grep` finds no secret. App fails with a clear message when a secret is missing, starts when set |
| U4 | Basket: `[Authorize]`, `ICurrentUser`, new routes/bodies, `ICatalogClient` + cache, server-side pricing at add and checkout, price-change cache drop | Basket unit tests (tampered price ignored, stock check, checkout re-prices) |
| U5 | Order: `[Authorize]`, `/mine`, ownership checks, `UserId` removed from commands, Admin policies; Payment uses the shared auth; gateway route policy check; frontend `api/basket.ts` / `api/order.ts` and their callers | Order unit + integration tests (another user's order → 404, admin allowed). `npm run lint && npm run test -- --run && npm run build` |
| U6 | Verification (section 11) + docs sync (section 12). Commit part 1 | All scenarios pass |

U2 touches three services, but only to swap in the shared extension. That is the one allowed cross-boundary step (as in the saga spec's U3).

## 10. Tests

**Unit**
- `JwtAuthenticationExtensions`: a missing, non-Base64 or too-short key throws at startup. A valid config builds. Policies exist.
- `HttpContextCurrentUser`: reads `sub`, throws `UnauthorizedException` when it is missing or invalid, `IsAdmin` follows the role claim.
- `ExceptionMiddleware`: each known exception maps to its status and ProblemDetails. An unknown exception returns the generic 500 with **no** exception text in the body. The full exception is logged.
- Basket:
  - add item with a tampered price in the request → the stored price is Catalog's (the request has no price field, so also assert the DTO cannot carry one);
  - unknown product → 404; quantity over stock → 400; quantity `0` removes the line;
  - checkout re-fetches with `bypassCache` and publishes fresh prices; an out-of-stock line → 400;
  - Catalog down → 503, and the cart is unchanged;
  - `ProductPriceChangedConsumer` updates carts and drops the cache key.
- Order: `GetOrder`/`Cancel` for another user's order → `NotFoundException`; Admin can; `GetMine` returns only the caller's orders.
- Identity: login failure is a 401 with the same message for unknown email and wrong password; duplicate register → 400.

**Integration** (existing fixtures; reuse `tests/FStore.Catalog.IntegrationTests/Auth/TestAuthHandler.cs`)
- Basket and Order: no token → 401. User A's token on user B's resource → 404. Admin on any order → 200.
- Basket: `PUT /api/basket/items` with an extra `price` property in the JSON stores the Catalog price (the property is ignored).
- Catalog: `GET /api/products/{id}` includes `stockQuantity` and works without a token. `POST/PUT/DELETE` need Admin.

**Frontend**
- Cart/checkout/orders tests use the new API shapes (no `userId`, no price).

## 11. Verification (end to end)

Prerequisites: a fresh `.env` (new secrets), `docker compose up -d --build`, every container healthy. Use the gateway on `5000` unless a step says otherwise.

1. **Tampered price ignored:**
   - register a user and log in;
   - `PUT /basket/api/basket/items` with `{ "productId": "<id>", "quantity": 1, "price": 0.01 }`;
   - `GET /basket/api/basket` shows the **Catalog** price.
2. **No cross-user access:**
   - with user A's token, create a basket and an order;
   - with user B's token, `GET`/`DELETE` A's order → 404 (per Q1), and B's `GET /basket/api/basket` shows only B's basket;
   - with no token, `GET /basket/api/basket` → 401.
3. **Server pricing at checkout:** raise the product's price in Catalog after adding it to the cart, then check out. The order uses the **new** price.
4. **Catalog stays public for reads:** `GET /catalog/api/products` with no token → 200. `POST` with a user token → 403. With an admin token → 201.
5. **Errors:** force an unexpected failure (for example stop SQL Server and call an endpoint). The body is generic ProblemDetails with a `traceId`, and the server log has the full exception with the same ID. Bad credentials → 401, a duplicate email → 400.
6. **Secrets:** `git grep` for the old JWT key, the old SA password and the old admin password in the **working tree** → no results. Start a service with `Jwt__SigningKeyBase64` empty → it refuses to start with a clear message.

## 12. Docs to update when done

- `context/architecture.md`: the shared auth in `FStore.Common`, the Basket → Catalog HTTP dependency (and the `catalog:product:{id}` cache key), and the new routes. Record the 401/404 rules.
- `context/progress-tracker.md`: move these units to Completed, record D1–D7, close or carry over the Open Questions, and list the manual steps in section 8 as **pending for the user**.
- `README.md`: only the env var table and the local secrets setup for now (the full rewrite is Phase 4).
- `.env.example` (kept in sync with every variable used, including `Services__Catalog__BaseUrl`).

## 13. Definition of Done

- [ ] Units U1–U6 complete, and every test in section 10 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass, and `npm run lint && npm run test -- --run && npm run build` pass in `src/Apps/FStore.Web`.
- [ ] Every scenario in section 11 passes.
- [ ] `git grep` finds no committed secret in the working tree, and `.env` is ignored.
- [ ] No endpoint accepts a `userId` from the client, and every Basket/Order endpoint requires a token.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 12 are updated.
- [ ] Open Questions 1–3 are answered, and the answers are recorded in `progress-tracker.md`.
- [ ] The user has been told about the manual steps in section 8 (rotate the secrets, change the existing admin password, optional history purge).
