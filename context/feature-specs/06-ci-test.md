# Feature Spec 06: CI, Tests and Production Compose

| | |
| --- | --- |
| **Status** | Implemented 2026-12-09 (open questions answered by their defaults, see progress-tracker.md). Not committed |
| **Phase** | Phase 4: CI, tests, frontend, docs, part 1 of 2 (`docs/project-plan.md`). Part 2 is `07-frontend-docs.md` |
| **Boundaries touched** | `.github/workflows/ci.yml`, new `docker-compose.prod.yml`, `.env.example`, `src/Apps/FStore.Web/Dockerfile` (API URL only), `tests/*`. No service production code |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `04-reliability.md`, `05-shared-code.md` |

---

## 1. Problem

- **CI is slow, noisy and incomplete.**
  - It restores and builds every csproj in a shell loop, then runs 11 test projects one by one.
  - It has leftover debug steps (`ls -la`, `find "*.sln"`).
  - There is no TRX report.
  - It does not run `npm run lint` or `npm run build`.
  - It does not pass the `Jwt__*` variables to the Docker job and has no `needs:` on it.
- **Images are pushed even when tests fail.** The `docker` job has no `needs: build-and-test`, and it runs on every push and PR (the steps are only guarded by `if: github.ref == 'refs/heads/master'`).
- **The published web image has the wrong API URL.** CI builds it with `VITE_API_BASE_URL=http://localhost:5000`, so the GHCR image can only work on the build machine. There is no production compose file that uses the GHCR images.
- **The saga is not tested as a whole.** Every consumer has unit tests, but nothing proves checkout reaches `Paid`, or that a decline ends `Cancelled` with stock released and the cart restored.
- **Small test debt:**
  - `CatalogApiFactory` ignores `_EFMigrationsHistory`, but the real table is `__EFMigrationsHistory`, so Respawn wipes migration history between tests.
  - The gateway has no tests.

## 2. Goal

- One fast CI workflow: restore, build and test the solution once, publish a TRX report, run frontend lint, test and build.
- Docker images are built and pushed only on pushes to `master`, and only after the tests pass.
- A `docker-compose.prod.yml` that runs the published GHCR images with the intended API URL, driven by `.env`.
- A saga test with the MassTransit test harness (success and decline paths).
- The small test debt above is closed.

### Non-goals

- Frontend routes, hooks and component tests, and the README: `07-frontend-docs.md`.
- Deployment automation to the VPS (SSH, Watchtower, etc.), TLS and the reverse proxy setup. The prod compose assumes a TLS-terminating proxy in front (spec 03 Q3).
- A real payment provider, new event contracts, or NuGet/npm version bumps.
- Already done, so not repeated here: `FStore.Payment.UnitTests`, the Catalog reserve/release consumer tests, the Basket and Order auth/ownership tests, the Identity refresh-token tests, and the per-service `ConsumerRegistrationTests`.

### Prerequisites

- Phases 1 to 3 are done and committed.
- Docker is available (integration tests use Testcontainers).

## 3. Target Design

### 3.1 CI workflow

```yaml
jobs:
  build-and-test:      # every push and PR
    steps: checkout, setup-dotnet, JWT env, restore, build, test (TRX), node setup, npm ci, lint, test, build
  docker:              # master pushes only
    needs: build-and-test
    if: github.event_name == 'push' && github.ref == 'refs/heads/master'
    strategy.matrix: one entry per image (catalog, basket, order, identity, payment, gateway, web)
```

### 3.2 `docker-compose.prod.yml`

- Same services, ports and env wiring as `docker-compose.yml`, but `image: ghcr.io/<owner>/fstore-<name>:${IMAGE_TAG:-latest}` instead of `build:`.
- Only the web port and the gateway port are published. SQL Server, Redis, RabbitMQ and the APIs stay on the internal network. RabbitMQ management is not exposed.
- Every required variable uses `${VAR:?}`. Restart policy `unless-stopped`. The health checks and `depends_on: service_healthy` from spec 04 are kept.
- The API URL comes from `PUBLIC_API_ORIGIN` (see D2).

## 4. Changes (units are in section 7)

### 4.1 CI cleanup (`.github/workflows/ci.yml`)

- Remove the `ls -la` and `find` debug steps and the per-project restore, build and test loops.
- One step each: `dotnet restore FStore.slnx`, `dotnet build FStore.slnx -c Release --no-restore`, `dotnet test FStore.slnx -c Release --no-build --logger "trx;LogFileName=results.trx" --results-directory TestResults`.
- Upload `TestResults/**/*.trx` with `actions/upload-artifact` (`if: always()`), and publish a summary (a test-report action or the artifact alone, see Q1).
- Keep the throw-away `Jwt__*` generation step at job level, and keep the per-project run order irrelevant (no step depends on another test project).
- Frontend steps in `src/Apps/FStore.Web`: `npm ci`, `npm run lint`, `npm run test -- --run`, `npm run build`. Keep `cache: npm` on `package-lock.json`.
- Add `concurrency` (cancel in-progress runs of the same ref) and keep `timeout-minutes`.
- CI must never edit `package-lock.json` (`npm ci` only).

### 4.2 Docker job

- `needs: build-and-test`, and run only on `push` to `master`. Pull requests and other branches build nothing and push nothing (see Q2 for building without pushing on PRs).
- Replace the seven copy-pasted build steps with a matrix over `{name, dockerfile, context}`. Tag with the commit SHA and `latest`. Keep `cache-from/to: type=gha`.
- The repository owner in the image names comes from `${{ github.repository_owner }}` (lower-cased), not a hard-coded `finnldecv`.
- The web image build arg is `VITE_API_BASE_URL=${{ vars.PUBLIC_API_ORIGIN }}` (a repository variable, see D2).

### 4.3 Production compose and API URL

- Add `docker-compose.prod.yml` as described in 3.2, and add its variables (`IMAGE_TAG`, `GHCR_OWNER`, `PUBLIC_API_ORIGIN`, and so on) to `.env.example` with placeholders.
- The frontend reads the API URL at build time today (`VITE_API_BASE_URL`), and `API_ORIGIN` at runtime for nginx CSP. Decide with Q3 whether the image becomes truly runtime-configurable (a generated `config.js` loaded by `index.html`) or stays build-time. The default here is runtime config (D2).
- `docker compose -f docker-compose.prod.yml config` must pass with a filled `.env`.

### 4.4 Saga test (MassTransit harness)

- New integration test class in `tests/FStore.Order.IntegrationTests` (it references the Order, Payment, Catalog and Basket Application assemblies, or a new `tests/FStore.Saga.IntegrationTests` project, see Q4). It uses `AddMassTransitTestHarness` with the real consumers from each Application assembly and in-memory databases.
- Scenario A, success: publish `BasketCheckoutEvent`, wait for the Order to reach `Paid`, assert Catalog stock decreased by the ordered quantity and `OrderConfirmedEvent` and `PaymentProcessedEvent` were consumed once.
- Scenario B, payment declined (total above $10,000): the Order ends `Cancelled`, Catalog stock is back to its starting value, and Basket received the restored items.
- Scenario C, stock failure: the Order ends `Cancelled`, no stock changed.
- A redelivered `BasketCheckoutEvent` with the same `CheckoutId` still gives one order (spec 04 D-level behaviour, in the saga).
- The test needs no broker. Assertions use `harness.Consumed.Any<T>()` / `Published.Any<T>()` with a timeout, never `Task.Delay`.

### 4.5 Test debt

- `CatalogApiFactory`: ignore `__EFMigrationsHistory` (two underscores) in Respawn, as the Order and Identity factories already do.
- Gateway tests: a small `tests/FStore.ApiGateway.IntegrationTests` (or unit) project that asserts the route policies (catalog GET anonymous, catalog write needs Admin, basket/order need a token, identity anonymous) and the 429 on `/identity/api/auth/*`. Add it to `FStore.slnx`. (See Q5.)

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | CI builds and tests `FStore.slnx` once, with a TRX report | One command to maintain, and a failure shows in one place. Matches the Verification section of the plan |
| D2 | The web image is configured at runtime (`config.js` from nginx env), with `PUBLIC_API_ORIGIN` as the single variable | One published image works on any domain, instead of rebuilding per environment |
| D3 | Docker images are pushed only after tests pass, on `master` pushes | No untested image can reach GHCR |
| D4 | The prod compose publishes only the web and gateway ports | Fewer exposed attack surfaces than the dev compose |
| D5 | The saga test uses the harness with in-memory databases, not Testcontainers | Fast, no broker needed, and it still runs the real consumers |

## 6. Open Questions

1. **TRX summary.** Is the artifact upload enough, or do you want a PR check summary (a third-party test-report action)? Default: artifact only, no new third-party action. *Needed before U1.*
2. **Docker build on PRs.** Should PRs build the images without pushing (catches Dockerfile breakage, slower), or skip the job? Default: skip. *Needed before U2.*
3. **Runtime API URL (D2).** OK to change the web Dockerfile/nginx so the API URL is runtime config? It touches `src/Apps/FStore.Web/Dockerfile` and `nginx/` (and `index.html`) only, and the frontend reads the value through `src/api/client.ts` in spec 07. If not, keep the build arg and publish one image per environment. *Needed before U3.*
4. **Where does the saga test live?** A new `tests/FStore.Saga.IntegrationTests` project (references all four Application assemblies, cleanest boundary) or inside `FStore.Order.IntegrationTests` (no new project)? Default: new project. *Needed before U4.*
5. **Gateway tests now?** The gateway has none. Add them here, or defer? Default: add (small). *Needed before U5.*
6. **Production domain and GHCR owner.** The progress tracker still asks which production domain and API base URL to use. The prod compose only needs the placeholder `PUBLIC_API_ORIGIN`, but CORS origins, the refresh cookie and the CSP need the real value at deploy time. *Needed before U3 is verified, not before it starts.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | CI cleanup: solution-level restore/build/test with TRX, frontend lint/test/build, remove debug steps, `concurrency` | Push to a branch: the `build-and-test` job is green and the TRX artifact is uploaded. Locally: `dotnet build` / `dotnet test FStore.slnx` and the three npm commands pass |
| U2 | Docker job: `needs`, master-only condition, matrix, owner from context | A PR run skips the job. A master run pushes seven images tagged with the SHA and `latest` (check in GHCR) |
| U3 | `docker-compose.prod.yml`, `.env.example` additions, runtime API URL for the web image (D2) | `docker compose -f docker-compose.prod.yml config` passes. Run it against locally built images tagged like the GHCR ones: all containers healthy, the web page calls `PUBLIC_API_ORIGIN` |
| U4 | Saga harness test (scenarios A to D) | The new tests pass and fail when a consumer registration is removed (check once by hand) |
| U5 | Test debt: Respawn table name in `CatalogApiFactory`, gateway tests | `dotnet test FStore.slnx` passes, and a Catalog integration test shows `__EFMigrationsHistory` intact between tests |
| U6 | Verification (section 9) and docs sync (section 10). Commit with spec 07 as the Phase 4 commit | All scenarios pass |

Each unit changes one boundary. U3 touches compose files and the web Dockerfile/nginx, which are deployment files, not frontend source.

## 8. Tests

**Integration (new)**
- The saga scenarios in 4.4 (A success, B decline, C stock failure, D duplicate `CheckoutId`).
- Gateway: catalog GET anonymous, catalog POST 401 without a token and 403 for a customer, basket and order 401 without a token, identity login anonymous, 429 after the configured limit with a `Retry-After` header.

**Regression**
- All existing test projects pass unchanged under the single `dotnet test FStore.slnx` run.

**CI itself (manual)**
- A deliberately failing test on a throw-away branch makes `build-and-test` fail, and no image is pushed.

## 9. Verification (end to end)

1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass, with a TRX file produced.
2. In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass.
3. CI: a PR runs build and tests (and no docker job). A push to `master` runs the tests first, then pushes the images. A failing test blocks the push.
4. `docker compose -f docker-compose.prod.yml config` passes with a filled `.env`, and a local run with the images tagged `IMAGE_TAG` brings every container to healthy, with only the web and gateway ports published (`docker compose ps`).
5. Through the gateway on the prod compose: one successful checkout reaches `Paid`, and an order over $10,000 ends `Cancelled` with the stock restored and the cart repopulated.
6. `git grep` finds no secret in the working tree, and the workflow contains no hard-coded owner or API URL.

## 10. Docs to update when done

- `context/architecture.md`: the CI/CD pipeline stages and the prod compose layout (published ports, GHCR images, runtime API URL).
- `context/progress-tracker.md`: move these units to Completed, record D1 to D5, close or carry over the Open Questions, and fix the notes "CI runs the Payment and EventBus unit tests. There are still no gateway tests" and the `CatalogApiFactory` Respawn note.
- `README.md`: only the prod deploy steps, which are in spec 07 (this spec supplies the facts).
- `docs/project-plan.md`: not edited (it changes only when the user changes the plan).

## 11. Definition of Done

- [ ] Units U1 to U6 complete, and every test in section 8 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass, with a TRX report in CI.
- [ ] `npm run lint`, `npm run test -- --run` and `npm run build` pass in CI.
- [ ] Images are pushed only from `master`, only after the tests pass.
- [ ] `docker-compose.prod.yml` uses the GHCR images and the intended API URL, and every container is healthy.
- [ ] The saga test covers checkout to `Paid` and decline to `Cancelled` (stock released, cart restored).
- [ ] No event contract changed, no NuGet or npm version bumped, `package-lock.json` untouched, `.env` untouched.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 5 are answered, and the answers are recorded in `progress-tracker.md`.
