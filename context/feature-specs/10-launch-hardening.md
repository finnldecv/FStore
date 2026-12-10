# Feature Spec 10: Launch Hardening

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 6: Seed data, media and launch hardening, part 2 of 2 (`docs/project-plan.md`). Part 1 is `09-seed-data-media.md` |
| **Boundaries touched** | One unit per boundary: Order (U1), the gateway with compose config (U2), Basket (U3), Identity (U4), then verification (U5) and docs (U6). No event contract change, no EF migration |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `context/progress-tracker.md` (Open Questions, Session Notes), `02-security-update.md`, `03-session-update.md`, `04-reliability.md`, `06-ci-test.md` |

---

## 1. Problem

Five things stand between the current build and a launch, all recorded in `progress-tracker.md`:

1. **Client-set order prices.** `POST /api/orders` (`OrdersController.Create`) takes `Items` with a `unitPrice` from the request body. Any signed-in user can create an order at any price. The frontend never calls it (checkout goes through Basket, which re-prices from Catalog), and the saga reads the order from the database, so this endpoint is only a hole.
2. **Hard-coded CORS origins.** The gateway allows `localhost`, `localhost:5173`, `localhost:80` and `https://fstore.com` in `Program.cs`. A different production domain needs a code change and a rebuild. The refresh cookie is `SameSite=Strict`, so the web and API origins must also be same-site (spec 03 Q3).
3. **Basket checkout can double-order.** Checkout publishes `BasketCheckoutEvent` and then deletes the cart. With RabbitMQ down the publish times out and the user sees a 504, but the event can be delivered later and create an order. The cart still exists, so the user retries and gets a **second** order, because every checkout call makes a new `CheckoutId`.
4. **Refresh tokens are never deleted.** Every login and refresh adds a `RefreshTokens` row. Expired rows stay forever.
5. **Manual and deferred work is untracked in one place.** The secrets rotation, the browser pass at 360/768/1440px, the Docker UI checkout and the `_error` runbook against a real broker were all left as "not run". `project-overview.md` still lists images as out of scope, and there is no deployment, API reference or backlog document.

## 2. Goal

- No client can set an order price.
- The gateway's allowed origins come from configuration, and the app refuses to start in Production without a valid list.
- Failed or timed-out retries with the same fingerprint reuse one checkout attempt; a changed fingerprint is blocked while that attempt is unresolved. Resolved identities are retained for 7 days, and no retry-safety guarantee is made after that finite window.
- Expired refresh tokens are removed on a schedule.
- The manual steps and deferred checks are listed once, with commands, and the project has `deployment.md`, `api-reference.md` and `backlog.md`.

### Non-goals

- A Basket outbox or moving Basket off Redis (D3).
- A real payment provider, order emails or admin order endpoints (Phase 7).
- A production domain decision (Q2). The code works with any domain, and the spec only needs placeholders.
- Rewriting git history. The spec lists the steps, and you decide (section 8).
- New EF migrations. The cleanup job (U4) deletes by `ExpiresAt` with the existing table (Q4).

### Prerequisites

- Phases 1 to 5 are done. Spec 09 U1 to U4 are done before U5 (the verification run needs the seeded catalogue).

## 3. Target Design

```text
POST /api/orders               removed. Orders are created only by the saga (BasketCheckoutEvent -> CreateOrderCommand)

Gateway CORS                   Cors:AllowedOrigins = "https://app.example.com"   (comma separated, absolute origins)
                               Production + empty list  -> start-up error

Basket checkout (retry-safe)   atomic Redis record  basket:checkout:{userId} = { fingerprint, checkoutId, state }
                               same fingerprint -> reuse the CheckoutId; unresolved publish -> block changed fingerprint
                               resolved records retained 7 days; unresolved records stay until reconciled/resolved
                               publish bounded to 5 s  -> on timeout: 503 "could not confirm; retry this checkout"

Identity                       RefreshTokenCleanupService (hosted, hourly)  deletes ExpiresAt < now - grace
```

## 4. Changes (units are in section 7)

### 4.1 Remove client-priced order creation (Order)

- Delete `OrdersController.Create` and `CreateOrderRequest`. Keep `CreateOrderCommand` and its handler, because the `BasketCheckoutConsumer` uses them.
- The gateway order route stays `Authenticated` for every method, so a stray `POST /order/api/orders` now gets 404/405 from the service.
- Remove or rewrite the tests that post an order through the controller. Add a test that `POST /api/orders` is not routable (404 or 405) for a signed-in customer and for an admin.
- If a future admin need appears ("create an order for a customer"), it must price from Catalog and is a new spec.

### 4.2 Configurable CORS (gateway)

- `CorsOptions` (`Cors:AllowedOrigins`), bound with `.Validate(...).ValidateOnStart()`. The value is one string split on commas and spaces, so one environment variable carries the list (D2).
- Each entry must be an absolute `http` or `https` origin with no path, query or trailing slash. `*` is rejected, because the policy uses `AllowCredentials`.
- Outside `Development` and `Testing`, an empty list stops the app with a message naming `CORS_ALLOWED_ORIGINS`. Development keeps working with no setting: `appsettings.Development.json` carries the `localhost` origins (`http://localhost:5173`, `http://localhost:80`, `http://localhost`).
- The `Frontend` policy reads the list instead of the hard-coded array. `Retry-After` stays exposed.
- `docker-compose.yml`: `Cors__AllowedOrigins: "${CORS_ALLOWED_ORIGINS:-http://localhost:5173,http://localhost}"`. `docker-compose.prod.yml`: `"${CORS_ALLOWED_ORIGINS:?}"` (required).
- `.env.example` documents `CORS_ALLOWED_ORIGINS` and repeats the same-site rule: the web origin and the `PUBLIC_API_ORIGIN` must share a registrable domain (for example `https://app.example.com` and `https://api.example.com`), or the `SameSite=Strict` refresh cookie is never sent.
- The old `fstore.com` literal and the web's `.env.production` placeholder (`VITE_API_BASE_URL=https://fstore.com`) are not the source of truth any more. The latter is only the build-time fallback (`PUBLIC_API_ORIGIN`, spec 06 D2). Update its comment, and leave its value alone until Q2 is answered.

### 4.3 Retry-safe checkout (Basket)

- `CheckoutBasketCommandHandler` builds a fingerprint of the cart lines (product id and quantity), the shipping address and the notes. Before publishing, it atomically creates or reads an attempt record at `basket:checkout:{userId}` containing the fingerprint, `CheckoutId` and publish-resolution state. Use an atomic Redis operation (for example, a Lua script) or equivalent coordination so concurrent requests for the same fingerprint select the same ID before either publishes.
- A retry with the same fingerprint reuses the attempt's `CheckoutId`. A changed fingerprint must not replace an attempt whose publish is unconfirmed: reject/defer checkout until reconciliation or explicit resolution establishes that the original event cannot still create an order. Only then may a changed fingerprint receive a new ID. Keep the existing `BasketCheckoutEvent` contract; Order's unique `CheckoutId` check remains the duplicate-order safeguard.
- A broker-accepted publish is still in flight, not resolved. Keep unresolved attempts without automatic expiry until reconciliation confirms a terminal outcome or explicit resolution establishes that the original event cannot still create an order. Retain resolved attempt identities for a finite 7-day period after resolution, covering delayed delivery and retries beyond the current 15-minute expiry. Once that period ends, the spec makes no automatic retry-safety guarantee; do not silently treat an expired identity as proof that an unresolved publish is safe to replace.
- The publish is bounded with a linked `CancellationTokenSource` (`BasketCheckoutOptions.PublishTimeoutSeconds`, default 5, validated 1 to 60). A timeout or a broker connection failure becomes `ServiceUnavailableException` (503, problem details) with the message "We could not confirm your order. Please retry this checkout; if the issue persists, contact support before starting a new checkout." A caller's own cancellation is not turned into a 503.
- After a successful publish the handler deletes the cart as today but keeps the attempt in flight; it is not resolved merely because the broker accepted the event. If the delete fails, the in-flight entry still makes a repeat call reuse the same ID. Once reconciled/resolved, retain its identity for 7 days.
- The frontend already shows the problem-details message on a failed checkout. U3 is backend only, and the message is read by the existing error display (check in U3 that a 503 shows the text rather than a generic failure).
- Redis key documented in `architecture.md` next to `basket:restored:{orderId}`.

### 4.4 Refresh token cleanup (Identity)

- `RefreshTokenCleanupService` (`BackgroundService`) in Identity.Infrastructure, started by the Identity API. Options `RefreshTokenCleanup:{Enabled, IntervalMinutes, GraceDays}`, defaults `true`, 60, 1, validated on start (interval 5 to 1440, grace 0 to 30).
- Each run deletes in batches of 1,000 (`ExecuteDeleteAsync`) the rows with `ExpiresAt < now - GraceDays`, until a batch is smaller than the batch size. Rows of a revoked family are kept until their own `ExpiresAt`, because reuse detection needs them while the token could still be valid.
- Errors are logged and the loop continues. The service stops on the host's cancellation token. It logs the number of deleted rows only when it deleted something.
- It is safe with more than one Identity instance (the delete is idempotent). It uses a scope per run for the `DbContext`.
- The service is disabled in the `Testing` environment unless a test turns it on, so the existing integration tests are not affected.
- No index on `ExpiresAt` (Q4), so there is no migration. If the table grows enough for the scan to matter, add the index in its own unit.

### 4.5 Verification, manual steps and docs

Sections 7 (U5, U6) and 8.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Remove `POST /api/orders` (not `AdminOnly`, not Catalog-priced) | Nothing calls it, and Basket is the only supported way to price an order. Less surface is safer than a guarded copy of a route that needs a Catalog client in Order. Q1 |
| D2 | One comma-separated `Cors:AllowedOrigins` string | One environment variable carries it, and the format is the same in Compose and `appsettings` |
| D3 | Make retries safe instead of adding a Basket outbox | Basket is Redis, which has no transaction with the bus. Atomic attempt identity and Order's unique `CheckoutId` check protect retries within the stated retention window (spec 04) |
| D4 | Bound the publish at 5 s and return 503, not 504 | The user gets a clear, retryable message quickly, and the problem-details format is the same as other outages |
| D5 | A fingerprint guards the reused `CheckoutId`; an unconfirmed attempt blocks changed input | Reusing an id for a different cart would silently return the first order, while replacing an unconfirmed attempt could allow a late event to create a second order |
| D6 | Cleanup keeps one day of grace and never touches live rows | Expired tokens cannot be refreshed anyway, and reuse detection only matters while a token could be valid |
| D7 | Manual steps stay in the spec as a checklist, not as code | They need secrets and a decision only you can make |

## 6. Open Questions

1. **How to close `POST /api/orders`?** Default: remove it (D1). Alternatives: `AdminOnly`, or price the items from Catalog. *Needed before U1.*
2. **Production domain.** What are the web origin and the API origin (they must be same-site)? The spec uses `https://app.example.com` and `https://api.example.com` as placeholders. The values only go into `.env`, so this can be answered after U2 but is needed before the first deploy. *Needed before U5.*
3. **Basket failure mode.** Default: reuse the same checkout attempt for matching retries, with a 5 s timeout and a 503 (D3, D4). Do you want a different timeout, or to accept the current 504 and only add the reused id? *Needed before U3.*
4. **Cleanup details.** Default: hourly, 1 day of grace, no new index. Change the schedule, the grace, or ask for the index (a separate migration unit)? *Needed before U4.*
5. **Reverse proxy for the docs.** `deployment.md` needs one concrete TLS proxy example. Default: a short Caddy example, written as one option, not a requirement. *Needed before U6.*
6. **Git history.** Do you want to purge the old secrets with `git filter-repo` (section 8)? The spec only lists the steps. *Your decision, not a unit.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Order: remove `Create` and `CreateOrderRequest`, fix tests | `dotnet build` and Order tests pass. `POST /api/orders` returns 404/405 for customer and admin. The saga tests still pass |
| U2 | Gateway: `CorsOptions`, the policy, tests. Compose files and `.env.example` for `CORS_ALLOWED_ORIGINS` | Gateway tests pass. A configured origin gets CORS headers and another origin does not. Production with an empty list refuses to start. `docker compose config` passes for both files |
| U3 | Basket: atomic checkout attempt identity and reused `CheckoutId`, publish timeout, 503 mapping, `BasketCheckoutOptions`, tests | Basket tests pass (section 9). Concurrent and sequential same-fingerprint requests reuse one ID; changed input gets a new ID only after the prior attempt is resolved |
| U4 | Identity: `RefreshTokenCleanupService`, options, tests | Identity tests pass. Expired rows past the grace are deleted, live and revoked-but-unexpired rows stay |
| U5 | Verification run (section 9) and the manual steps (section 8) | Every scenario passes, and each manual step is ticked by you or marked as deferred in the tracker |
| U6 | Docs: `deployment.md`, `api-reference.md`, `backlog.md`, `project-overview.md`, README, `architecture.md`, tracker (section 10) | The docs match the code, and `git grep fstore.com` shows no hard-coded origin in source |

Each of U1 to U4 touches one boundary. U5 and U6 change no code.

## 8. Manual steps (you do these)

They need secrets and your decisions, so they are not done by Claude. Details are in `progress-tracker.md` → Session Notes.

1. **Rotate the JWT key.** `openssl rand -base64 32`, put it in `.env` as `JWT_SECRET_KEY`, redeploy. Every current token stops working, so everyone signs in again.
2. **Rotate the SQL `sa` password.** Change `SQL_SA_PASSWORD` in `.env` and inside SQL Server (`ALTER LOGIN sa WITH PASSWORD = '...'`), or recreate the volume if the data is disposable.
3. **Change the admin password** through Identity. `ADMIN_PASSWORD` only applies when the admin is first created.
4. **Decide on the git history.** The old values are still in old commits ("Add key" and others). Treat them as compromised either way. To purge them: `git filter-repo`, force-push, and have every clone re-clone. Skipping this is acceptable once the values are rotated.
5. **Set the repository variable** `PUBLIC_API_ORIGIN` (the fallback baked into the web bundle) before the first push to `master`.
6. **Set `CORS_ALLOWED_ORIGINS`, `PUBLIC_API_ORIGIN` and `TRUSTED_PROXY_NETWORK`** in the production `.env` (Q2).
7. **Check existing production data** before the first deploy of spec 04's unique index: no duplicate `PaymentRecords.OrderId` (`SELECT OrderId, COUNT(*) FROM PaymentRecords GROUP BY OrderId HAVING COUNT(*) > 1`).

## 9. Tests and Verification

**Unit / integration**
- **Order (U1):** `POST /api/orders` is not routable for a customer and an admin; `GET mine`, `GET {id}` and `DELETE` keep their ownership tests; the saga tests (`FStore.Saga.IntegrationTests`) pass.
- **Gateway (U2):** `CorsOptions` parses commas and spaces, rejects `*`, a path, a trailing slash and a non-http scheme; the policy answers a configured origin and not another; Production with an empty list throws, Development with no setting uses the `localhost` origins.
- **Basket (U3):**
  - Concurrent requests and sequential retries with the same fingerprint select the same `CheckoutId` before publishing.
  - Changed quantity, product, or address while the prior publish is unconfirmed is rejected/deferred; after reconciliation or explicit resolution, a changed fingerprint gets a new `CheckoutId`.
  - Identity survives beyond 15 minutes; resolved attempt records are retained for 7 days after resolution, and tests verify behavior at the retention boundary. An unresolved attempt is not silently expired or replaced.
  - A publish that never completes (a fake `IEventBus` that waits) returns 503 within the timeout, and the cart is **not** deleted.
  - A successful publish deletes the cart but keeps the accepted attempt in flight until it is reconciled/resolved.
  - Cancelling the request is not a 503.
  - `BasketCheckoutOptions` rejects 0 and 61.
- **Identity (U4):** rows expired for more than the grace are deleted (more than one batch), rows inside the grace and live rows stay, a revoked row with a future `ExpiresAt` stays, errors do not stop the loop, and the service is off when `Enabled` is false.

**End to end (U5)**
1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass. In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass.
2. `docker compose up -d --build` (with `SEED_DEMO_DATA=true`): every container is healthy.
3. **Order price hole:** with a customer token, `POST` an order with `unitPrice: 0.01` through the gateway. It is rejected (404/405) and no order is created.
4. **CORS:** a request with `Origin: https://evil.example` gets no `Access-Control-Allow-Origin`, and one from a configured origin does. Start the prod compose with `CORS_ALLOWED_ORIGINS` unset: compose stops on the missing variable.
5. **Retry after failed publishes:** stop RabbitMQ and check out a seeded product twice, with both attempts failing before RabbitMQ accepts either event. Each response is 503 within about 5 s and the cart remains; both attempts use the same `CheckoutId`. Restart RabbitMQ and retry; exactly one order is created and reaches `Paid`.
6. **Late delivery:** separately, use a controlled accepted `BasketCheckoutEvent` whose delivery is delayed, then retry the same checkout. Both deliveries use the same `CheckoutId`; after releasing the delayed event, exactly one order exists and reaches `Paid`.
7. **Cleanup:** insert an expired `RefreshTokens` row (expiry older than the grace) and run with `IntervalMinutes` low. It disappears after the next run, and the log line shows the count.
8. **Deferred checks from earlier specs:**
   - Browser pass at 360, 768 and 1440px on home, product, cart, checkout, orders, login and admin (spec 08 section 8).
   - A full UI checkout (reaches `Paid`) and one decline (Pro Squat Rack, ends `Cancelled`, stock restored, cart repopulated).
   - The `_error` runbook against a real broker: make a consumer fail permanently, find the message in `<queue>_error`, fix, and move it back as the README says. Record what was missing in the README.
9. `git grep -nE "fstore\.com" -- src/ ':!src/Apps/FStore.Web/.env.production'` finds no origin in source outside tests; the tracked `.env.production` fallback is excluded until Q2 is answered. `git grep` finds no secrets.

## 10. Docs to update when done

- **New `context/deployment.md`:** the VPS layout, the prod compose commands, the `.env` variables that matter at launch (`PUBLIC_API_ORIGIN`, `CORS_ALLOWED_ORIGINS`, `TRUSTED_PROXY_NETWORK`, `IMAGE_ORIGINS`, `GHCR_OWNER`, `IMAGE_TAG`), the same-site domain rule, a TLS proxy example (Q5), backups for the SQL, Redis and RabbitMQ volumes and a restore check, rollback by `IMAGE_TAG`, and the section 8 checklist.
- **New `context/api-reference.md`:** every endpoint through the gateway with its method, auth policy, request and response shape, and the events each flow publishes and consumes. Built from the controllers, with `POST /api/orders` absent.
- **New `context/backlog.md`:** one prioritised list that replaces the scattered "Open Questions" follow-ups: Phase 7 features, the Basket outbox idea, the `ExpiresAt` index, the `style-src 'unsafe-inline'` CSP note, the cart-row stepper, and sale/new/rating data.
- `context/project-overview.md`: move "Product images" from Out of Scope to Features (an optional image URL per product, plus the demo seed), and keep upload as out of scope.
- `context/architecture.md`: the `basket:checkout:{userId}` Redis key, `Cors:AllowedOrigins`, the refresh-token cleanup service, and the removed order endpoint.
- `context/ai-workflow-rules.md`: add the three new context files to the "Keeping Docs in Sync" list.
- `context/progress-tracker.md`: units to Completed, decisions D1 to D7, the deferred checks marked done or still open, and the open-question list reduced to what is left.
- `README.md`: the new env variables in the table and the CORS and same-site note.
- `CLAUDE.md`: add the new context files to the "read before substantial work" line only if you want them there.

## 11. Definition of Done

- [ ] Units U1 to U6 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx`, `dotnet test FStore.slnx`, and the frontend lint, test and build pass.
- [ ] Every end-to-end scenario in section 9 passes.
- [ ] No endpoint accepts a client price for an order.
- [ ] The gateway's allowed origins come from configuration only, and Production refuses to start without them.
- [ ] Retries reuse the same checkout attempt for the stated 7-day resolved-identity retention window, unresolved attempts cannot be replaced with a new ID, and a broker outage returns a 503 within the timeout. No retry-safety guarantee is claimed after the retention window.
- [ ] Expired refresh tokens are removed, and live ones are never touched.
- [ ] The manual steps in section 8 are each done by you or recorded as deferred.
- [ ] No event contract changed (`BasketCheckoutEvent` is untouched), no migration was added, no NuGet or npm version changed, and `package-lock.json` and `.env` are untouched.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 5 are answered, and the answers are recorded in `progress-tracker.md`.
