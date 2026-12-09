# Feature Spec 07: Frontend Route Guards, Frontend Tests and Docs

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 4: CI, tests, frontend, docs, part 2 of 2 (`docs/project-plan.md`). Part 1 is `06-ci-test.md` |
| **Boundaries touched** | `src/Apps/FStore.Web` (routes, auth, styles, tests), `README.md`, `context/*.md`, `CLAUDE.md` (only the route-guard line if needed). No backend code |
| **Related context** | `context/ui-context.md`, `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `03-session-update.md`, `06-ci-test.md` |

---

## 1. Problem

- **There are no route guards.** `CLAUDE.md` describes `ProtectedRoute` / `AdminRoute`, but neither exists in `src/`. Any visitor can open `/cart`, `/checkout`, `/orders` and `/admin/*`. The API refuses them, but the user sees broken pages instead of a redirect to login, and a customer sees the admin UI.
- **A stray `\` is rendered** after the `/admin/products/create` route in `App.tsx`.
- **Leftover Vite starter styles** in `src/index.css` (`#root` fixed width, centred text, `.hero`) affect the layout.
- **The frontend does not read the runtime API URL** (needed by `06-ci-test.md` D2, if Q3 there is accepted).
- **Frontend tests** do not cover the guards, the admin pages, order history or order detail.
- **The README is out of date.**
  - It claims an OpenAPI page at the gateway (`http://localhost:5000/openapi`), but the gateway has no OpenAPI endpoint.
  - It lacks the auth/session flow, the full env var table and the production deploy steps.
  - The checkout flow text is right, but there is no diagram that includes the Catalog stock step.
  - The `_error` queue has no runbook (open item from spec 04).

## 2. Goal

- `/cart`, `/checkout`, `/checkout/success`, `/orders`, `/orders/:id` need a signed-in user, and `/admin/*` needs the Admin role. Everyone else is redirected to `/login` (with a way back) or to `/`.
- No stray `\`, no leftover starter CSS.
- The API base URL is read from one place and works with the runtime config of spec 06.
- Frontend tests cover the guards and the pages that had none.
- The README and context docs match the code: a correct saga diagram, the auth/session flow, the env var table, production deploy steps and the `_error` runbook.

### Non-goals

- Any backend change. An `OrderDto.CancellationReason`, an Admin order list/ship/deliver endpoint and a server-side "add N to basket" would each need a backend unit first (see Q2, Q3).
- A visual redesign, new pages, or new UI libraries.
- Changing how the session works (`03-session-update.md`: token in memory, refresh cookie).
- CI, Docker and compose files (`06-ci-test.md`).

### Prerequisites

- Phases 1 to 3 are done. Spec 06 U3 is done (or Q1 below is answered "build-time") before U4 of this spec.
- `AuthContext` already exposes the user, role, and a loading state during the silent refresh (spec 03 U3). Confirm the exact fields before U1.

## 3. Target Design

```tsx
// src/shared/ProtectedRoute.tsx
<ProtectedRoute>            // needs a user, else <Navigate to="/login" state={{ from: location }} replace />
<AdminRoute>                // needs role Admin, else <Navigate to="/" replace /> (or /login if signed out)
```

```tsx
// App.tsx
<Route element={<ProtectedRoute />}>
  <Route path="/cart" ... /> <Route path="/checkout" ... /> <Route path="/checkout/success" ... />
  <Route path="/orders" ... /> <Route path="/orders/:id" ... />
</Route>
<Route element={<AdminRoute />}>
  <Route path="/admin/products" ... /> <Route path="/admin/products/create" ... /> <Route path="/admin/products/edit/:id" ... />
</Route>
```

The guards are a UX convenience. The gateway and services still enforce auth (spec 02 D3), so a guard is never the only protection.

## 4. Changes (units are in section 7)

### 4.1 Route guards (`src/Apps/FStore.Web/src`)

- Add `ProtectedRoute` and `AdminRoute` (layout-route style, rendering `<Outlet />`).
- While `AuthContext` is still doing the silent refresh on load, render the same loading spinner (not a redirect), so a reload on `/orders` does not bounce a signed-in user to `/login`.
- A signed-out visitor goes to `/login` and `LoginPage` returns them to the page they asked for (`location.state.from`), defaulting to `/`. Allow only an in-app path (starts with `/`, not `//`) as the return target, so the redirect cannot be used to leave the site.
- A signed-in non-admin on `/admin/*` is redirected to `/` (no 403 page). The admin links in the layout stay hidden for non-admins as they are today.
- Update `App.tsx` with the structure in section 3 and **remove the stray `\`** after the create route. Keep the catch-all `*` route.
- `CheckoutSuccessPage` stays reachable only to signed-in users (it follows the order flow).

### 4.2 Cleanup

- Delete the leftover Vite starter rules in `src/index.css` that are not used by the app (`#root` width and centring, `.hero`, and similar). Check each rule against the pages before deleting it, and compare a few screens before and after.
- Replace the stale `README.md` inside `src/Apps/FStore.Web` only if it is the Vite template text (see Q4).

### 4.3 API base URL

- `src/api/client.ts` already owns all HTTP. Make it read the base URL from one helper: the runtime value from `window.__APP_CONFIG__?.apiOrigin` (set by the generated `config.js` from spec 06) and fall back to `import.meta.env.VITE_API_BASE_URL`, then `http://localhost:5000`.
- No other file builds a URL by hand. Add a unit test for the fallback order.

### 4.4 Frontend tests

Use Vitest and Testing Library as the existing `features/**.test.tsx` files do. Wrap in a router and a mocked `AuthContext`.

- **Guards:** signed-out to `/login` with `from`, signed-in customer reaches `/orders`, customer on `/admin/products` goes to `/`, admin reaches it, the loading state shows the spinner and does not redirect, the `from` target rejects `//evil.example`.
- **Login:** returns to `from` after sign-in.
- **Admin pages:** product list renders, delete asks for confirmation, create/edit form validation (required name, price greater than 0, stock not negative) and submit calls the right API function.
- **Orders:** `OrderHistoryPage` lists orders with the status badge mapping (`ui-context.md`), empty state, and error state. `OrderDetailPage` shows items, totals and the badge, and the cancel button is shown only for statuses that allow it.
- **Basket mutations:** confirm `api/basket.ts` sends only `{productId, quantity}` (already true, keep the test) and that `CartPage` and the product page do not send price or name.
- Fix any existing `features/**.test.tsx` that the guards or the route nesting break.

### 4.5 README (`README.md`)

- **Saga diagram:** a Mermaid sequence or flow diagram with Basket, Order, Catalog (stock reserved / failed), Payment, and the `OrderCancelledEvent` compensation (stock released, cart restored). The text in "The Event-Driven Checkout Flow" stays accurate and matches the diagram.
- **Auth and session flow:** login returns the access token in the body (kept in memory) and sets the httpOnly refresh cookie scoped to `/identity/api/auth`. A silent refresh runs on load, the 401 interceptor retries once, refresh tokens rotate with reuse detection, and logout clears the cookie. Mention the 15-minute access token.
- **Env var table:** every variable in `.env.example` (including `PUBLIC_API_ORIGIN`, `TRUSTED_PROXY_NETWORK`, `RateLimiting__*`, `Jwt__Refresh*`, `OTEL_EXPORTER_OTLP_ENDPOINT`, `Database__MigrateOnStartup`, the prod compose variables from spec 06), with required/optional and a short description. Generate the list by diffing against `.env.example` so none is missed.
- **Production deploy steps:** create `.env`, set `PUBLIC_API_ORIGIN` and the image tag, `docker compose -f docker-compose.prod.yml pull && up -d`, run behind a TLS-terminating proxy (set `TRUSTED_PROXY_NETWORK`; the same-site web and API origins), first-start admin seed, how to roll back (`IMAGE_TAG`), and the manual secret rotation steps from `progress-tracker.md`.
- **OpenAPI claim:** remove the "API Gateway (OpenAPI)" link (D2).
- **`_error` runbook:** a short section on finding messages in `<queue>_error` in the RabbitMQ UI (15672), reading the fault headers, and moving them back to the original queue with the Shovel/move-messages feature after the cause is fixed.
- Keep the existing quick start, testing and technical-decisions sections. Update the Testing section for the new saga and gateway tests and the CI behaviour.

### 4.6 Context docs

Section 10.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Guards are layout routes (`<Outlet />`) in `shared/` | One place per rule, `App.tsx` stays readable |
| D2 | Remove the OpenAPI claim instead of adding Scalar to the gateway | A gateway code change does not belong in a docs/frontend unit, and the gateway has no spec to publish. Revisit if you want API docs (Q5) |
| D3 | The loading state shows a spinner, never redirects | Prevents a signed-in user being sent to `/login` on every reload |
| D4 | Non-admin on `/admin/*` is redirected to `/` | Simple, and the real protection is `AdminOnly` at the gateway |
| D5 | The `from` return path accepts only a local path | Avoids an open redirect |

## 6. Open Questions

1. **Runtime or build-time API URL?** Section 4.3 follows spec 06 D2 (runtime `config.js`). If Q3 in spec 06 is answered "build-time", drop 4.3's runtime branch and keep `import.meta.env.VITE_API_BASE_URL` only. *Needed before U4.*
2. **`OrderDto.CancellationReason`.** The tracker suggests showing the cancel reason in the badges. That needs a backend unit first (Order API, then the frontend). Do it before this spec, or leave the badge as is? Default: leave as is. *Needed before U3.*
3. **Server-side "add N to basket".** The client still reads the quantity and sets the sum, so two simultaneous adds can lose one (spec 02 follow-up). A fix needs a Basket API change. Default: out of scope, keep as is. *Needed before U3.*
4. **`src/Apps/FStore.Web/README.md`.** Is it the Vite template text? If so, replace it with a short pointer to the root README. *Needed before U2.*
5. **API docs.** Do you want OpenAPI/Scalar on the gateway for development (the other option in the plan)? Default: no (D2). *Needed before U5.*
6. **Customer-facing "Admin" link.** Confirm the layout already hides admin navigation for non-admins (`ui-context.md`), so the guard is the second line and not the only one. *Needed before U1.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | `ProtectedRoute`, `AdminRoute`, wire into `App.tsx`, remove the stray `\`, `from` return in `LoginPage` | `npm run lint`, `npm run test -- --run`, `npm run build` pass. Manually: signed-out `/orders` goes to `/login` and returns after sign-in, a customer on `/admin/products` goes to `/`, a reload on `/orders` stays |
| U2 | Clean `index.css` (and the web `README.md` if Q4 says so) | Build passes. The home, product, cart and admin pages look the same or better (before/after check) |
| U3 | Frontend tests for guards, login return, admin pages, orders, basket (section 4.4) | The new tests pass and the full suite is green |
| U4 | API base URL helper in `api/client.ts` (runtime config, build-time fallback) and its test | Tests pass. With the spec 06 image, changing `PUBLIC_API_ORIGIN` changes the URL the page calls without a rebuild |
| U5 | README (diagram, auth flow, env table, prod deploy, runbook, remove OpenAPI link, Testing section) | Every command in the README runs as written. The env table matches `.env.example` |
| U6 | Context docs sync (section 10) and Phase 4 verification (section 9). Commit with spec 06 as the Phase 4 commit | All scenarios pass |

U1 to U4 are frontend only. U5 and U6 are docs only, so no unit mixes boundaries.

## 8. Tests

**Unit / component (Vitest)**
- Guards: all cases in 4.4, including loading and the unsafe `from`.
- API base URL: runtime value, then build-time value, then default.
- Admin, order history, order detail and login-return tests listed in 4.4.

**Manual (browser, one pass)**
- Signed out: `/cart`, `/checkout`, `/orders`, `/admin/products` all go to `/login`.
- Customer: can reach cart, checkout, orders, and is redirected from `/admin/products`.
- Admin: can reach `/admin/products`, create and edit.
- Reload on each protected page keeps the user there.

## 9. Verification (end to end)

1. In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass.
2. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` still pass (nothing backend changed).
3. `docker compose up -d --build`: every container is healthy. Run the manual pass in section 8 on `http://localhost:5173`.
4. Run one successful checkout (reaches `Paid`) and one decline (an order over $10,000 ends `Cancelled`, stock restored, cart repopulated) through the UI.
5. The stray `\` is gone from `App.tsx` (no line there ends in `\`), and `git grep -i openapi README.md` finds nothing.
6. Follow the README's production deploy steps against `docker-compose.prod.yml` on a clean directory: it brings the stack up with the intended API URL (this is the Phase 4 verification in `docs/project-plan.md`).

## 10. Docs to update when done

- `context/ui-context.md`: the route guards, the redirect rules and the loading state.
- `context/architecture.md`: the frontend route table (public / signed-in / admin), and the runtime API URL.
- `context/progress-tracker.md`: move these units to Completed, record D1 to D5, close or carry over the Open Questions, remove the `index.css` and `_error` runbook notes, and mark Phase 4 complete once spec 06 is also done.
- `CLAUDE.md`: the `ProtectedRoute` / `AdminRoute` sentence stays true once U1 is done. Update it only if the file location or names differ. Update the Commands section if CI or compose commands changed in spec 06.
- `README.md`: section 4.5 (this is the main docs deliverable).

## 11. Definition of Done

- [ ] Units U1 to U6 complete, and every test in section 8 passes.
- [ ] `npm run lint`, `npm run test -- --run` and `npm run build` pass, and so do `dotnet build FStore.slnx` and `dotnet test FStore.slnx`.
- [ ] Every scenario in section 9 passes.
- [ ] `ProtectedRoute` and `AdminRoute` exist and protect the routes listed in section 2. The stray `\` is gone.
- [ ] The README has the accurate saga diagram, the auth/session flow, the env table, the production deploy steps and the `_error` runbook, with no OpenAPI claim.
- [ ] No backend code, event contract, NuGet or npm version changed, and `package-lock.json` and `.env` are untouched.
- [ ] No invariant in `architecture.md` is broken (the access token still lives only in memory).
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 6 are answered, and the answers are recorded in `progress-tracker.md`.
