# Feature Spec 09: Demo Seed Data and Product Media

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 6: Seed data, media and launch hardening, part 1 of 2 (`docs/project-plan.md`). Part 2 is `10-launch-hardening.md` |
| **Boundaries touched** | Catalog (seed and image host allow-list, no migration) in units U1 and U2, then `src/Apps/FStore.Web` (placeholder images, nginx CSP) in U3, then compose and `.env.example` in U4. No other service, gateway or event changes |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ui-context.md`, `context/ai-workflow-rules.md`, `08-ui-polish.md` |

---

## 1. Problem

- **A fresh stack has no products.** There is no seed in the repo, so the storefront is empty until an admin creates every category and product by hand. The new product cards, filter pills and image placeholder from spec 08 cannot be seen or checked.
- **There is no image source.** `Product.ImageUrl` exists (spec 08 C1/C2) but nothing fills it. The validator accepts only an absolute `http(s)` URL (`ImageUrlRules`), so a relative path such as `/images/x.svg` is rejected.
- **Image hosts are wide open.** The web CSP allows `img-src 'self' data: https:` (`nginx/snippets/security-headers.conf.template`), and Catalog accepts any host. An admin can point a product at any site, which leaks the visitor's IP and referrer to that site and makes tracking pixels possible.
- **The two rules can drift.** If we narrow only the CSP, an admin who pastes a URL from another host sees a broken image with no reason given.

## 2. Goal

- `docker compose up -d --build` on a clean machine shows a catalogue with categories, about 20 products, images, and examples of every state the UI has (in stock, low stock, out of stock, no image).
- The seed is opt-in, never runs in Production, and never changes existing data.
- Image URLs can be limited to a configured list of hosts, enforced the same way by Catalog (on save) and the browser (CSP).

### Non-goals

- Image **upload** and object storage (D1). Admins keep pasting a URL.
- Multiple images per product, galleries, resizing or a CDN.
- Seeding users, baskets or orders. The admin account already comes from `AdminSettings`.
- A new EF migration. The seed writes to existing tables only.
- Real product photos. The seed ships generated placeholders (D2).

### Prerequisites

- Phases 1 to 5 are done (`Product.ImageUrl` and its validators exist).
- The Catalog migrations run at start-up (`Database:MigrateOnStartup`, default true). The seed runs after them, so with the flag off the seed expects an already migrated database.

## 3. Target Design

```text
Catalog start-up:  MigrateIfEnabledAsync  ->  DemoDataSeeder.SeedAsync (only if enabled)
                       Seed:DemoData:Enabled = true
                       and environment is not Production
                       and Categories AND Products are both empty
                   one SaveChanges: 4 categories + 20 products (one transaction)

Image URL          http://localhost:5173/images/products/<slug>.svg      (served by the web container)
Save a product     ImageUrlRules  ->  absolute http(s)  ->  host in ProductImages:AllowedOrigins (if the list is set)
Browser            CSP img-src 'self' data: <IMAGE_ORIGINS>             (or https: when the list is unset)
```

One variable, `IMAGE_ORIGINS` (D4), feeds both the Catalog list and the CSP, so they cannot disagree.

## 4. Changes (units are in section 7)

### 4.1 Demo seed (Catalog)

- `DemoDataSeeder` in `FStore.Catalog.Infrastructure/Data/Seed/`, called from `Program.cs` right after `MigrateIfEnabledAsync`.
- Typed options `DemoSeedOptions` (`Seed:DemoData:{Enabled, ImageBaseUrl}`) with `.Validate(...).ValidateOnStart()`. `Enabled` defaults to false. When enabled, `ImageBaseUrl` must be an absolute `http(s)` URL without a trailing slash.
- Rules:
  - Enabled **and** `Environment.IsProduction()` is a start-up error (fail fast, like the admin seed), not a silent skip. A seed flag copied into a production `.env` must be noticed.
  - Runs only when both `Categories` and `Products` are empty. Otherwise it logs `Demo seed skipped: catalog already has data` and does nothing.
  - Uses the domain constructors (`new Category(name)`) and the `Product` setters, and `Money.Usd(...)`. It does not go through MediatR, so no validators run and no events are published (Basket's cache has nothing to invalidate for new products). The image URLs it writes still follow `ImageUrlRules`, so a later admin edit of a seeded product validates.
  - Writes everything in one `SaveChangesAsync`, so a failure leaves the catalog empty and the next start retries.
- Data (categories and products). Names are generic, with no real brand:

| Category | Product (slug) | Price | Stock | Note |
| --- | --- | --- | --- | --- |
| Footwear | Trail Runner (`trail-runner`) | 89.00 | 25 | |
| Footwear | Court Classic (`court-classic`) | 74.50 | 40 | |
| Footwear | Everyday Slip-On (`everyday-slip-on`) | 59.00 | 18 | |
| Footwear | Winter Boot (`winter-boot`) | 129.00 | 8 | |
| Footwear | Studio Sandal (`studio-sandal`) | 39.00 | 0 | out of stock |
| Apparel | Merino Base Layer (`merino-base-layer`) | 64.00 | 30 | |
| Apparel | Rain Shell Jacket (`rain-shell-jacket`) | 149.00 | 12 | |
| Apparel | Training Tee (`training-tee`) | 29.00 | 50 | |
| Apparel | Fleece Hoodie (`fleece-hoodie`) | 79.00 | 22 | |
| Apparel | Tapered Joggers (`tapered-joggers`) | 54.00 | 35 | |
| Accessories | Canvas Backpack (`canvas-backpack`) | 69.00 | 20 | |
| Accessories | Wool Beanie (`wool-beanie`) | 24.00 | 45 | |
| Accessories | Sport Cap (`sport-cap`) | 22.00 | 60 | |
| Accessories | Crew Socks 3-Pack (`crew-socks-3-pack`) | 18.00 | 100 | |
| Accessories | Leather Belt (`leather-belt`) | 35.00 | 3 | low stock |
| Equipment | Yoga Mat (`yoga-mat`) | 42.00 | 28 | |
| Equipment | Resistance Bands Set (`resistance-bands-set`) | 26.00 | 40 | |
| Equipment | Insulated Bottle (`insulated-bottle`) | 31.00 | 55 | |
| Equipment | Foam Roller (`foam-roller`) | 33.00 | 15 | **no image**, shows the placeholder |
| Equipment | Pro Squat Rack (`pro-squat-rack`) | 10500.00 | 2 | above $10,000, so the mock payment declines it (decline demo) |

- Each product gets a one or two sentence description. `ImageUrl` is `{ImageBaseUrl}/{slug}.svg`, except the Foam Roller (null).

### 4.2 Image host allow-list (Catalog)

- Typed options `ProductImageOptions` (`ProductImages:AllowedOrigins`, a list), parsed from one string split on spaces and commas, each entry an origin (`scheme://host[:port]`, no path). Validated on start: every entry must be an absolute `http(s)` origin, otherwise the app does not start.
- `ImageUrlRules.MustBeValidImageUrl` also requires the URL's origin to be in the list **when the list is not empty**. An empty list keeps today's behaviour (any host), so existing deployments are unaffected. The error message names the rule ("Image URL host is not allowed.").
- Both `CreateProductValidator` and `UpdateProductValidator` get the options through their constructor. Stored URLs are not re-checked, so products saved before the list was set keep working (their images may be blocked by the CSP, which is the intended nudge to fix them).

### 4.3 Placeholder images and CSP (web)

- `src/Apps/FStore.Web/public/images/products/<slug>.svg`: 19 generated SVGs (4:3, 800x600, no scripts, no external references, under 3 KB each). One warm-palette gradient per category and a simple shape per product, with no brand marks. They are our own generated artwork, so there is no licence to track.
- `src/Apps/FStore.Web/scripts/generate-product-images.mjs`: the generator (Node, no new dependency), run by hand; its output is committed so the build needs nothing extra. The SVG colours are literals by necessity (images cannot read CSS tokens). This is the one exception to the "no raw hex" rule, recorded in `ui-context.md`.
- CSP: `img-src 'self' data: ${IMG_SRC_EXTRA}` in `security-headers.conf.template`. A small script in `nginx/` (run by the image's `docker-entrypoint.d` before `envsubst`) sets `IMG_SRC_EXTRA` to `$IMAGE_ORIGINS` when it is set, and to `https:` when it is empty (today's behaviour, Q3). The web container receives `IMAGE_ORIGINS`. `data:` stays for the placeholder icon.

### 4.4 Compose and env

- `docker-compose.yml` (dev): the Catalog service gets `Seed__DemoData__Enabled: "${SEED_DEMO_DATA:-false}"` and `Seed__DemoData__ImageBaseUrl: "${SEED_IMAGE_BASE_URL:-http://localhost:5173/images/products}"`.
- Both compose files: Catalog gets `ProductImages__AllowedOrigins: "${IMAGE_ORIGINS:-}"` and the web service gets `IMAGE_ORIGINS: "${IMAGE_ORIGINS:-}"`.
- `docker-compose.prod.yml` does **not** pass the seed variables, so the seed cannot be switched on there by accident (and the Production check is a second guard).
- `.env.example` documents `SEED_DEMO_DATA` (commented, `true` for a demo), `SEED_IMAGE_BASE_URL` and `IMAGE_ORIGINS`.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Keep the pasted `ImageUrl`. No upload endpoint or object storage yet | The goal is a usable catalogue, not a media pipeline. Upload needs storage, auth, size and type limits, and a cleanup story, which is a spec of its own. Revisit when the shop has real photos to host (Q1) |
| D2 | Generated SVG placeholders in the web `public/` folder | No licence risk, tiny, the same on every machine, and served by a container that already exists |
| D3 | The seed writes through the domain and DbContext, not the API | No admin token needed at start-up, runs once, and stays out of the event flow |
| D4 | One variable, `IMAGE_ORIGINS`, drives both the CSP and the Catalog list | The browser and the server cannot disagree about which hosts are allowed |
| D5 | Empty `IMAGE_ORIGINS` keeps the current open behaviour | Existing deployments do not break on upgrade. Production should set it (documented, Q3) |
| D6 | The seed is a start-up error in Production when enabled | A demo flag in a real `.env` must be noticed, not ignored |
| D7 | No migration | The seed uses existing tables and the allow-list is configuration only |

## 6. Open Questions

1. **Upload or URL?** Default: URL only (D1). Answer "upload" if you want storage (MinIO/R2) now; it becomes its own spec. *Needed before U1.*
2. **Demo content.** Is the generic footwear/apparel/accessories/equipment catalogue in 4.1 what you want, or do you have your own names and prices? Default: as written. *Needed before U1.*
3. **Default CSP in production.** With `IMAGE_ORIGINS` unset the CSP keeps `https:` (D5). Prefer strict by default (`'self' data:` only)? That would block admin-pasted external images until the variable is set. Default: keep `https:`, and tell the operator to set the variable. *Needed before U3.*
4. **Seed in the dev compose by default?** Default: opt in with `SEED_DEMO_DATA=true`, so a developer who wants an empty catalogue gets one. *Needed before U4.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Catalog: `DemoSeedOptions`, `DemoDataSeeder`, the `Program.cs` call, and tests | `dotnet build FStore.slnx` and the Catalog tests pass. On an empty database with the flag on, 4 categories and 20 products exist. A second start adds nothing |
| U2 | Catalog: `ProductImageOptions`, `ImageUrlRules` allow-list, validators, and tests | Catalog tests pass. With a list set, a URL on another host is a 400. With the list empty, behaviour is unchanged |
| U3 | Web: the generator script, 19 SVGs, nginx CSP script and template, and a test for the CSP output | `npm run lint`, `npm run test -- --run` and `npm run build` pass. The web image's CSP shows the configured origins, or `https:` when unset |
| U4 | Compose files, `.env.example` | `docker compose config` passes for both files. The prod file has no seed variables |
| U5 | Docs sync (section 10) and the section 9 run | All scenarios pass |

U1 and U2 are backend only and U3 is frontend only, so no unit mixes boundaries (U1 and U2 are separate because the second changes validators the first does not touch).

## 8. Tests

**Unit (Catalog)**
- `DemoSeedOptions`: disabled by default, enabled with a bad or trailing-slash `ImageBaseUrl` fails validation, a valid one passes.
- `DemoDataSeeder` (InMemory DB, as in `InMemoryDbContextFactory`): seeds 4 categories and 20 products; seeds nothing when a product or a category already exists; the Foam Roller has a null `ImageUrl`; one product has stock 0 and one has stock 3; every non-null `ImageUrl` passes `ImageUrlRules`; running twice leaves 20 products.
- Production check: enabled with `Production` throws a clear start-up error.
- `ProductImageOptions`: parses spaces and commas, rejects an entry with a path or a non-http scheme.
- Validators: with an empty list any host passes; with a list, an allowed origin passes and another host fails with the message; `javascript:` and relative URLs still fail; the existing `ImageUrlTests` stay green.

**Integration (Catalog)**
- Creating a product with an image on an allowed origin returns 201, and on another origin returns 400 (list set); no change with an empty list.

**Frontend**
- A test (or script check) that renders the CSP template with and without `IMAGE_ORIGINS` and asserts the `img-src` value.
- Existing `ProductCard` and `ProductImage` tests stay green.

**Manual (browser, one pass)**
- The product list shows 20 cards with images, the Foam Roller shows the placeholder, the Studio Sandal shows out of stock, and the category pills filter correctly.

## 9. Verification (end to end)

1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass. In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass.
2. With `SEED_DEMO_DATA=true` in `.env`: `docker compose up -d --build`, every container is healthy, and `GET http://localhost:5000/catalog/api/products` (through the gateway, no token) returns the seeded products with `imageUrl` values that load from `http://localhost:5173/images/products/`.
3. Restart the stack: no duplicate products. Create a product by hand first, wipe nothing, restart with the flag on: the seed logs that it skipped.
4. Set `ASPNETCORE_ENVIRONMENT=Production` with the flag on: Catalog refuses to start with the seed message.
5. Set `IMAGE_ORIGINS="https://images.example.com"`: the web response header `Content-Security-Policy` has `img-src 'self' data: https://images.example.com`, and saving a product with an image on another host returns 400 with the host message. Unset it: the header shows `https:` again and any host is accepted.
6. Run one successful checkout of a seeded product (reaches `Paid`, stock goes down), and one order for the Pro Squat Rack (declined by the mock, ends `Cancelled`, stock restored, cart repopulated).

## 10. Docs to update when done

- `context/progress-tracker.md`: units to Completed, decisions D1 to D7, close or carry over the open questions, and the Phase 6 line under Current Phase.
- `context/architecture.md`: the Catalog start-up sequence (migrate, then optional seed), the new config keys `Seed:DemoData:*` and `ProductImages:AllowedOrigins`, and the image rules.
- `context/ui-context.md`: the generated placeholder images and their raw-hex exception, the CSP `img-src` rule, and the no-image/out-of-stock/low-stock examples.
- `README.md`: the demo seed (how to switch it on), `IMAGE_ORIGINS`, and the new rows in the env table.
- `context/project-overview.md`: the "product images" out-of-scope line is corrected in spec 10 (U6), not here.

## 11. Definition of Done

- [ ] Units U1 to U5 complete, and every test in section 8 passes.
- [ ] `dotnet build FStore.slnx`, `dotnet test FStore.slnx`, and the frontend lint, test and build pass.
- [ ] Every scenario in section 9 passes.
- [ ] A clean stack with `SEED_DEMO_DATA=true` shows 20 products with images. The seed never runs in Production, and never changes an existing catalogue.
- [ ] `IMAGE_ORIGINS` limits both the CSP and the Catalog validators, and an empty value keeps today's behaviour.
- [ ] No migration, event contract, NuGet or npm version changed, and `package-lock.json` and `.env` are untouched.
- [ ] No invariant in `architecture.md` is broken (Catalog still owns its datastore, and the seed publishes no events).
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 4 are answered, and the answers are recorded in `progress-tracker.md`.
