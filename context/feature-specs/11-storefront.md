# Feature Spec 11: Storefront Features

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 7: Storefront and admin features, part 1 of 2 (`docs/project-plan.md`, items 2, 3 and 4). Part 2 is `12-admin-features.md` |
| **Boundaries touched** | One unit per boundary: Catalog domain and EF migration (U1, own unit), Catalog application and API (U2, U3), frontend (U4 to U7), docs (U8). Gateway, Order, Basket and Identity are not touched |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `context/ui-context.md`, `context/backlog.md`, `08-ui-polish.md`, `09-seed-data-media.md` |

---

## 1. Problem

The storefront works end to end, but the customer-facing pages are thin:

1. **Product detail shows one image and no stock signal.** `Product.ImageUrl` is a single optional URL. The page cannot show a gallery, and a shopper cannot tell that only 2 items are left. `StockQuantity` is already in `ProductDto`.
2. **Browsing is limited.** `GetProductsQuery` filters by search term, category and price range, but has no sort order. There is no sale price, so the `--state-sale` token from spec 08 is unused.
3. **Site polish gaps.** Unknown routes silently redirect to `/` (`path="*"` in `App.tsx`), an empty cart has no clear next step, and every page has the same `<title>` and no meta description.

## 2. Goal

- The product page shows a gallery of up to 5 images and a low-stock indicator.
- The product list can be sorted by price (both ways), newest and name, and a product can carry an optional sale price shown on cards, detail, cart and checkout totals.
- Unknown routes show a 404 page, an empty cart shows a clear state with a link back to the shop, and each page sets its own title and meta description.

### Non-goals

- "New" and rating badges. They need Catalog data that does not exist (reviews), and stay in the backlog.
- Image upload or storage (spec 09 Q: still pasted URLs), colour/size selectors, wishlist, dark mode.
- Scheduled or time-boxed sales. A sale price is a plain optional value an admin sets or clears.
- Server-side rendering or prerendering. Meta tags are set on the client only, so crawlers that do not run JavaScript will not see them (Q5).
- Order emails and admin order management (`12-admin-features.md`), and a real payment provider (backlog).

### Prerequisites

- Phases 1 to 6 are done. Spec 09's `IMAGE_ORIGINS` allow-list also applies to gallery images.

## 3. Target Design

```text
Product (Catalog)    + SalePrice : decimal?     (null = not on sale; > 0, < Price, at most 2 decimal places)
                     + AdditionalImageUrls      (0..4 extra URLs; ImageUrl stays the primary image)

GET /api/products    + ?sortBy=newest|name|priceAsc|priceDesc   (default: newest)
ProductDto           + decimal? SalePrice, IReadOnlyList<string> ImageUrls (primary first), DateTime CreatedAt

Basket pricing       line price = SalePrice ?? Price, read from Catalog at add and at checkout (server-side, as today)
Frontend             /products/:id gallery + "Only N left"   |   list sort control   |   <NotFoundPage/>   |   usePageTitle()
```

## 4. Changes (units are in section 7)

### 4.1 Catalog data model (own migration unit)

- `Product.SalePrice` (`Money?` or `decimal?`, same currency as `Price`), and `Product.AdditionalImageUrls` stored as a separate `ProductImages` table (`ProductId`, `Url`, `SortOrder`) so the list is queryable and bounded. Owned collection, not JSON, to keep the SQL Server provider simple.
- Domain rules: `SalePrice > 0`, `SalePrice < Price`, and no more than 2 fractional digits (matching `decimal(18,2)`); at most 4 additional images; when `Price` changes to a value at or below `SalePrice`, the sale price is cleared.
- One EF migration that adds the column and the table. No data backfill. Existing rows get `SalePrice = null` and no extra images.
- `CreatedAt` already exists on `BaseEntity`. If it does not, the same migration adds it (check in U1).

### 4.2 Catalog application and API

- `CreateProductCommand` and `UpdateProductCommand` accept `SalePrice` and `AdditionalImageUrls`. Validators: URLs use the same rule as `ImageUrl` (absolute `https`, max length, host in the allow-list where one is configured); reject sale prices with more than 2 fractional digits before the positive and below-regular-price checks, matching the domain rule from 4.1.
- `GetProductsQuery` gains `SortBy` (enum, default `Newest`). The handler applies the order before paging, with `Id` as the tie-breaker so paging is stable. An unknown value is a validation error (400).
- Sort by price uses the **effective price** (`SalePrice ?? Price`), so a sale item sorts where the shopper sees it.
- `ProductDto` additions are additive and optional (`SalePrice`, `ImageUrls`, `CreatedAt`). `ImageUrl` stays and keeps its meaning (primary image).
- `ProductPriceChangedEvent` must carry the effective price so Basket's cached lines follow a sale start or end. If the event has only `Price` today, add an additive `SalePrice` field; do not rename or remove fields (Q3).

### 4.3 Basket and checkout totals

- Basket already re-prices from Catalog on add, update and checkout. The only change is reading the effective price from the product response (`SalePrice ?? Price`). This is one Basket unit if the DTO field is not already picked up by the typed client; otherwise no Basket change is needed (check in U3).
- Order totals come from the checkout event lines, which Basket built from the effective price. Order is not touched.

### 4.4 Product detail (frontend)

- Gallery: one large image, a thumbnail strip when there is more than one, keyboard focusable thumbnails, `alt` text from the product name plus an index. A broken image falls back to the existing placeholder, per image.
- Low-stock indicator: `StockQuantity` 0 shows "Out of stock" and disables add-to-cart; 1 to 5 shows "Only N left" in the warning token; above 5 shows nothing. The threshold is one constant (Q2). Stock is advisory, because Catalog still reserves at checkout and can reject.
- Sale price: the sale price in `--state-sale`, the regular price struck through, on the card and the detail page. Cart and checkout show the unit price the server returned.

### 4.5 Catalog browsing (frontend)

- A sort `<select>` next to the existing filters, state kept in the URL query string (`?sort=priceAsc`) with the other filters, so a sorted view survives reload and can be linked. Changing the sort resets to page 1.
- Query keys include the sort value. The admin product form gets an optional sale price field and up to four additional image URL fields, with the same client-side checks as the validators.

### 4.6 Site polish (frontend)

- `NotFoundPage` for `path="*"` (replaces the redirect), with a link home and the shared layout. The route does not touch auth, so signed-out users see it too.
- Empty cart: icon, one sentence and a "Continue shopping" button, instead of an empty table.
- `usePageTitle(title, description?)` hook in `src/shared`, used by every page: sets `document.title` to `"<page> | FStore"` and the `meta[name=description]`, and restores the default on unmount. Product detail uses the product name and the first 150 characters of its description.
- Static defaults for `<title>`, description and Open Graph tags in `index.html`. No new dependency (Q5).

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Extra images in a `ProductImages` table, primary stays `ImageUrl` | Keeps every existing consumer of `ImageUrl` working, and gives a bounded, ordered list |
| D2 | `SalePrice` is a plain optional value, not a schedule | A schedule needs a clock source and an expiry job. An admin can set and clear it today with no new moving parts |
| D3 | Sort by effective price | Shoppers compare what they pay, not the list price |
| D4 | Default sort `newest` | Matches what the list shows today (insertion order), so nothing visibly changes until the shopper picks a sort |
| D5 | Sort and filters live in the URL | Shareable and reload-safe, and the existing filters already work this way (check in U5) |
| D6 | Client-side titles with a small hook, no head library | One hook covers every page, and a new dependency needs a plan step |
| D7 | Catalog migration is its own unit, before any code that reads the new columns | `ai-workflow-rules.md`: migrations go in their own unit |

## 6. Open Questions

1. **How many images per product?** Default: primary plus up to 4 extra. *Needed before U1.*
2. **Low-stock threshold.** Default: 5 or fewer. Per-product thresholds are out of scope. *Needed before U4.*
3. **Sale price in events.** Default: add an additive `SalePrice` to `ProductPriceChangedEvent`. Alternative: keep the event as is and have Basket always read Catalog (a stale cart line then lasts until the next read). *Needed before U2.*
4. **Sale percentage badge.** Default: show only the struck-through price, not a "-20%" badge. *Needed before U5.*
5. **SEO depth.** Default: client-side titles and static Open Graph tags only. If search traffic matters, prerendering is a separate spec. *Needed before U7.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Catalog domain: `SalePrice`, `ProductImages`, rules, **EF migration** | Catalog unit tests cover the domain rules. Migration applies to an empty and to a seeded database, and existing rows keep working |
| U2 | Catalog application and API: command and DTO changes, validators, `SortBy`, event field (Q3), tests | Catalog tests pass (section 9). `GET /api/products?sortBy=priceAsc` is ordered by effective price |
| U3 | Basket: read the effective price (only if needed, see 4.3), tests | Basket tests pass. A sale product is added at its sale price, and checkout re-prices it |
| U4 | Frontend: product detail gallery, low-stock indicator, sale price display, tests | Frontend lint, test and build pass. Out-of-stock disables add-to-cart |
| U5 | Frontend: sort control, URL state, admin form fields, tests | Frontend lint, test and build pass. Reload keeps the sort |
| U6 | Frontend: `NotFoundPage`, empty-cart state, tests | Frontend lint, test and build pass. `/nope` shows the 404 page |
| U7 | Frontend: `usePageTitle`, `index.html` defaults, tests | Frontend lint, test and build pass. Titles change per route |
| U8 | Docs (section 10) and the end-to-end run (section 9) | The docs match the code, every scenario passes |

U1 to U3 are backend, U4 to U7 are frontend. Each unit touches one boundary.

## 8. Manual steps (you do these)

1. **Confirm the open questions** (section 6) before U1.
2. **Pick a few real image URLs** for at least one product with a gallery, or accept the seed's placeholder images for the run in section 9.
3. **Apply the migration** on any non-disposable environment through the normal deploy (`Database:MigrateOnStartup`), after a database backup (`deployment.md`).

## 9. Tests and Verification

**Unit / integration**
- **Catalog domain (U1):** sale price must be positive, below price and have at most two fractional digits (`0.80` is valid for regular price `1.00`); `0.801` is rejected; setting a price at or below the sale price clears the sale; a fifth extra image is rejected.
- **Catalog application (U2):** each `SortBy` value orders correctly (including equal prices, and sale vs regular prices); paging is stable across pages; an unknown sort is 400; create and update persist the sale price and images; both validators reject `0.801` and accept `0.80` for regular price `1.00`; invalid URLs and a sale price at or above the price are rejected; `ProductDto` carries `ImageUrls` with the primary first.
- **Basket (U3):** adding a sale product uses the sale price; a sale ending between add and checkout is re-priced at checkout.
- **Frontend (U4 to U7):**
  - gallery switches the main image, a broken image shows the placeholder;
  - stock 0 / 1 to 5 / above 5 show the three states, and the button is disabled at 0;
  - sale price renders both prices;
  - the sort control changes the request and the URL, and resets the page;
  - unknown routes render the 404 page, empty cart renders the empty state;
  - `usePageTitle` sets and restores the title and description.

**End to end (U8)**
1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass. In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass.
2. `docker compose up -d --build` (with `SEED_DEMO_DATA=true`): every container is healthy.
3. As admin, give a product a sale price and two extra images. The card shows both prices, and the detail page shows a three-image gallery.
4. Sort by price ascending and descending: the order changes, the sale product sorts by its sale price, and a reload keeps the sort.
5. Set a product's stock to 3: the detail page shows "Only 3 left". Set it to 0: add-to-cart is disabled.
6. Add the sale product to the cart and check out: the order total uses the sale price, and the order reaches `Paid`.
7. Open `/does-not-exist` signed out and signed in: the 404 page shows. Empty the cart: the empty state shows. Each page has its own tab title.
8. `git grep` finds no secrets, and the colour grep from spec 08 finds no hard-coded hex in the new components.

## 10. Docs to update when done

- `context/architecture.md`: the new Product fields, the `ProductImages` table, the sort contract and the effective-price rule.
- `context/api-reference.md`: `sortBy` on `GET /api/products`, the new product fields, and the event change if Q3 is taken.
- `context/ui-context.md`: gallery, low-stock states, sale price styling, sort control, 404 page, empty cart, `usePageTitle`.
- `context/backlog.md`: remove items 3 (the storefront parts) and the sale-price part of 12; keep the new and rating badges.
- `context/progress-tracker.md`: units to Completed, decisions D1 to D7, answers to the open questions.
- `README.md`: only if the product fields it lists change.

## 11. Definition of Done

- [ ] Units U1 to U8 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx`, `dotnet test FStore.slnx`, and the frontend lint, test and build pass.
- [ ] Every end-to-end scenario in section 9 passes.
- [ ] A product page shows a gallery and the right stock state; a sale price is used by the card, the basket and the order total, and always comes from the server.
- [ ] Sorting is stable across pages and survives a reload.
- [ ] Unknown routes show the 404 page, and every page sets its own title.
- [ ] The Catalog migration is in its own unit, no applied migration was edited, and event changes are additive.
- [ ] No NuGet or npm version changed, and `package-lock.json` and `.env` are untouched.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 5 are answered, and the answers are recorded in `progress-tracker.md`.
