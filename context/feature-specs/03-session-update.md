# Feature Spec 03: Session Update (refresh tokens, in-memory token, rate limiting, headers)

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 2: Security, part 2 of 2 (`docs/project-plan.md`). Part 1 is `02-security-update.md` |
| **Boundaries touched** | Identity, ApiGateway, `FStore.Web`, `nginx.conf`, `docker-compose.yml`, `.env.example` |
| **Related context** | `context/architecture.md`, `context/ui-context.md`, `context/ai-workflow-rules.md`, `context/feature-specs/02-security-update.md` |

---

## 1. Problem

- **Sessions are weak.** The access token lives in `localStorage` (readable by any XSS), and there is no refresh
  token, so a stolen token works until it expires with no way to revoke it.
- **No brute-force protection** on login/register/refresh.
- **The web server sends no security headers.**

## 2. Goal

- A short-lived access token held **in memory** only, plus a rotating refresh token in an httpOnly cookie, with reuse detection.
- A page reload keeps the user logged in (silent refresh), and logout revokes the session on the server.
- Login, register and refresh are rate limited at the gateway.
- The web server sends security headers.

### Non-goals

- Access control, server-side pricing, error handling and secrets: `02-security-update.md`.
- `ProtectedRoute`/`AdminRoute` and the README rewrite: Phase 4.
- A cleanup job for expired refresh tokens (note for Phase 3), MFA, password reset and external login providers.

### Prerequisites

- Spec 02 units U1–U3 are done: the shared `AddFStoreJwtAuth`, the new `ExceptionMiddleware` (401 `UnauthorizedException`) and the secrets cleanup. The gateway and Identity must already use `Jwt:*`.

## 3. Target Design

```mermaid
sequenceDiagram
    autonumber
    participant W as Web (React)
    participant G as API Gateway
    participant S as Basket / Order
    participant I as Identity

    W->>G: POST /identity/api/auth/login
    G->>I: (rate limited)
    I-->>W: 200 { accessToken } + Set-Cookie refresh (httpOnly, Secure, SameSite=Strict, Path=/identity/api/auth)
    W->>W: keep accessToken in memory only
    W->>G: GET /basket/api/basket (Bearer accessToken)
    G->>G: validate JWT, apply route policy
    G->>S: forward
    S->>S: validate JWT again, ICurrentUser reads "sub"
    S-->>W: the caller's own basket
    Note over W,I: access token expires
    W->>G: POST /identity/api/auth/refresh (cookie only)
    G->>I: forward
    I->>I: rotate refresh token (reuse of an old one revokes the family)
    I-->>W: 200 { accessToken } + Set-Cookie new refresh
```

The services still validate the token themselves (spec 02, D3), so a request that bypasses the gateway is rejected too.

## 4. Service Changes

### 4.1 Gateway: rate limiting and cookies

- **Rate limiting:** `AddRateLimiter` with a fixed-window partition **by client IP** for `/identity/api/auth/login`, `/register` and `/refresh`
  (for example 10 requests/minute for login and register, 30/minute for refresh). Over the limit → 429 with `Retry-After`.
  A separate, looser global limit for everything else (e.g. 300/minute/IP).
  Behind a reverse proxy the real client IP comes from `X-Forwarded-For`, so enable `UseForwardedHeaders` with `KnownProxies` configured, or every client shares one bucket.
- Keep forwarding `Authorization` (spec 02). The refresh cookie is `Path=/identity/api/auth`, so the gateway must not strip `Set-Cookie` or `Cookie` on that route.

### 4.2 Identity: refresh tokens

**Domain/Infrastructure**
- New entity `RefreshToken { Id, UserId, TokenHash, FamilyId, ExpiresAt, CreatedAt, CreatedByIp?, UsedAt?, RevokedAt?, ReplacedByTokenId? }`.
  - The raw token is 32+ random bytes, Base64Url, **never stored**. Store `SHA-256(token)`.
  - Unique index on `TokenHash`, and an index on `(UserId, FamilyId)`.
- Migration `AddRefreshTokens`.
- Options: `Jwt:RefreshTokenDays` (default 7). Add to `JwtOptions` and `.env.example`.

**Behaviour**
- `POST /login`: on success, create a new family, set the cookie, and return `{ accessToken, expiresAt, user }` in the body. The refresh token is **not** in the body.
- `POST /refresh` (reads the cookie, no body, no bearer needed):
  - hash and look up the token; missing/expired/revoked → 401 and clear the cookie;
  - **reuse detection:** a token used within the previous 10 seconds is treated as a concurrent refresh and returns 409 without revoking the family. A used token outside that overlap window, or any revoked token, revokes the **whole family** and returns 401. A stolen-then-reused token logs the attacker and the user out of refresh; it does not immediately invalidate access JWTs already issued to that family;
  - otherwise mark it used, create the next token in the same family (`ReplacedByTokenId`), set the cookie, and return a new access token.
  - Rotation runs in one transaction with an atomic claim. A concurrent request that loses the claim within the 10-second overlap window does not revoke the winner's successor.
  - Prepare the user, roles and access token before rotating so failures in session preparation leave the current refresh token usable.
- `POST /logout`: revoke the family of the cookie's token, clear the cookie, return 204 (also when there is no cookie).
- **Access-token revocation policy:** access JWTs are validated statelessly by the gateway and each service; authenticated requests do not look up refresh-token family status. Set `Jwt:AccessTokenMinutes` to 15. Reuse detection and logout revoke the refresh family but leave already-issued access JWTs valid until their `exp`, so the accepted post-revocation exposure window is at most 15 minutes from the last access-token issuance. No per-request session-revocation check is in scope.
- Cookie: `HttpOnly; Secure; SameSite=Strict; Path=/identity/api/auth; Max-Age = RefreshTokenDays`. In the Development environment over plain HTTP, `Secure` is relaxed through config so local dev works.
- A user who is deleted or disabled can no longer refresh (check on every refresh).
- A cleanup of expired tokens is out of scope here (a note for Phase 3).

### 4.3 Web server (`nginx.conf`)

Add to the web container:
`Content-Security-Policy` (default-src 'self'; the API origin in `connect-src`; no inline script),
`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` (or CSP `frame-ancestors 'none'`),
`Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy` (camera, microphone, geolocation off),
and `Strict-Transport-Security` (only meaningful behind TLS; see Open Question 3).

## 5. Frontend (`src/Apps/FStore.Web`)

Only the token and session handling. The API shape changes (`api/basket.ts`, `api/order.ts`) are in spec 02, and the route guards come in Phase 4.

- **Token in memory.** `AuthContext` keeps `accessToken` and `user` in React state. Remove every `localStorage` read/write of the token and the user.
- **Silent refresh on load:** on mount, call `POST /identity/api/auth/refresh` (with credentials). Success → set state. 401 → logged out. The app shows a short loading state until this finishes, so a reload does not flash the login page.
- **axios:** `withCredentials: true` for the identity base URL. The request interceptor adds `Authorization: Bearer` from the in-memory token. The response interceptor, on a 401 from a non-auth endpoint:
  - starts **one** refresh and queues the other failed requests behind it;
  - retries each queued request once with the new token;
  - a confirmed 401 from refresh clears the state and redirects to login; network errors and HTTP 503 propagate without clearing state or redirecting, so callers may retry. A request that already retried is not retried again (no loop).
- **Logout** invalidates any pending refresh result and clears local state immediately, then calls `POST /logout`.

## 6. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Refresh token: hashed, rotating, reuse detection by family, httpOnly + SameSite=Strict cookie scoped to `/identity/api/auth` | Limits XSS impact (token never in JS) and CSRF (cookie only sent to the auth path, and only same-site) |
| D2 | Access token in memory, never in `localStorage` | A stolen script can't read it from storage. Cost: silent refresh on every page load |
| D3 | Rate limiting at the gateway, by client IP | One place for all clients. Needs correct forwarded-IP handling behind a proxy |
| D4 | 15-minute stateless access JWTs; family revocation stops refresh but does not invalidate issued JWTs before expiry | Accepts a maximum 15-minute exposure window without adding a session lookup to every authenticated request |

## 7. Open Questions and Resolved Policy

1. **Parallel refresh from two browser tabs — resolved:** use a 10-second overlap window. A duplicate request gets 409 without revoking the family; reuse after the window revokes it.
   *Needed before U1.*
2. **Access-token lifetime — resolved before U1:** use `Jwt:AccessTokenMinutes = 15` and accept the exposure window in D4; do not add a per-request session-revocation lookup.
3. **TLS termination and HSTS.** Is TLS terminated at a reverse proxy in front of compose (Caddy/nginx/Traefik)? `Secure` cookies and HSTS require HTTPS in production, and the rate limiter needs the proxy's IP in `KnownProxies`. *Needed before U2.*

## 8. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Identity: `RefreshToken` entity + migration, login cookie, `/refresh`, `/logout`, rotation + reuse detection, `Jwt:RefreshTokenDays` | Identity unit + integration tests (rotation, reuse revokes the family, logout, expired) |
| U2 | Gateway: `AddRateLimiter`, forwarded headers, cookie pass-through. `nginx.conf` security headers. Compose/CORS check for cookies | Manual: 11th login in a minute → 429. Response headers present |
| U3 | Frontend: in-memory token, silent refresh, 401 interceptor with a queue, logout, updated tests | `npm run lint && npm run test -- --run && npm run build` |
| U4 | Verification (section 10) + docs sync (section 11). Commit part 2 | All scenarios pass |

## 9. Tests

**Unit**
- Identity refresh: a valid token rotates (old marked used, new in the same family); expired → 401; unknown → 401.
- Reuse of a used token revokes the family, so even the newest token then fails. Logout revokes the family. The stored value is a hash, never the raw token. A disabled user can't refresh.

**Integration**
- Login sets the cookie with `HttpOnly`, `SameSite=Strict` and the right `Path`, and the body has no refresh token. `/refresh` with that cookie returns a new access token and a new cookie.

**Frontend**
- `AuthContext`: restores the session through `/refresh` on mount, never touches `localStorage`.
- The interceptor: two parallel 401s trigger exactly **one** refresh and both requests are retried. A refresh 401 logs out; network and 503 failures preserve state and don't redirect. Logout invalidates an in-flight result, and retried requests don't loop.

## 10. Verification (end to end)

Prerequisites: a fresh `.env`, `docker compose up -d --build`, every container healthy. Use the gateway on `5000`.

1. **Sessions:**
   - after login, the browser storage (local and session) holds no token, and the cookie is `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/identity/api/auth`;
   - reload the page → still logged in (silent refresh);
   - submit two refreshes concurrently with the same cookie → one succeeds and the other returns 409; the new cookie remains valid. Reuse the old cookie after 10 seconds → 401 and the newest refresh token stops working; any access JWT already issued remains valid until its 15-minute expiry;
   - logout → `/refresh` returns 401, while an access JWT already issued for that family remains valid until expiry (no more than 15 minutes after issuance).
2. **Rate limit:** 11 failed logins in a minute from one IP → 429 with `Retry-After`. Normal use is unaffected.
3. **Headers:** `curl -I` on the web origin shows the CSP, `nosniff`, frame and referrer headers.

## 11. Docs to update when done

- `context/architecture.md`: the `RefreshTokens` table, the cookie and refresh flow, and the gateway rate limits.
- `context/progress-tracker.md`: move these units to Completed, record D1–D3, and close or carry over the Open Questions.
- `context/ui-context.md`: the in-memory token and silent refresh behaviour, and the new loading state on first paint.
- `.env.example`: `Jwt__RefreshTokenDays` and the rate-limit settings.

## 12. Definition of Done

- [ ] Units U1–U4 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass, and `npm run lint && npm run test -- --run && npm run build` pass in `src/Apps/FStore.Web`.
- [ ] Every scenario in section 10 passes.
- [ ] No token is stored in `localStorage` or `sessionStorage`.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 11 are updated.
- [ ] Open Questions 1–3 are answered, and the answers are recorded in `progress-tracker.md`.
