# Feature Spec 08: UI Polish from the Design System

| | |
| --- | --- |
| **Status** | Draft. Open questions are answered (section 6). Ready to implement |
| **Phase** | Phase 5: UI upgrade (`docs/project-plan.md`) |
| **Boundaries touched** | Catalog (product image URL: domain, one EF migration, API) in units C1 and C2, then `src/Apps/FStore.Web` (styles, shared components, page markup, tests), `package.json` + lock (Inter font only). No other service, gateway or event changes |
| **Related context** | `context/ui-context.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `07-frontend-docs.md` |
| **Design source** | The design-system board supplied with the request (brand colours, typography, buttons, inputs, navigation, product cards, thumbnails, selectors, badges, icons) |

---

## 1. Problem

The storefront works but looks like stock Bootstrap: a dark navbar, default blue buttons, `Card shadow-sm` product tiles
with text only, and default form controls. There is a design system for the look we want (warm off-white pages, black
primary buttons, red accent, pill filters, big product cards), but nothing in the app uses it.

`ui-context.md` currently says "light, Bootstrap defaults, no hard-coded hex values". That doc has to change with this spec.

## 2. Goal

Restyle the existing pages to match the design system **without changing behaviour, routes, API calls or query keys**.

- One set of design tokens (CSS variables, mapped onto Bootstrap's variables) is the single source of colours, type,
  radius and spacing. Components use tokens and Bootstrap utilities, never raw hex.
- The shared pieces (header, buttons, inputs, badges, product card, filter pills, status badges) look like the board.
- Every page keeps working at mobile, tablet and desktop widths, with visible focus states and AA text contrast.

### Non-goals

- New features or flows: wishlist, share, save design, customize, membership, product reviews or ratings, 3D view,
  colour/size selection. The board shows them, but the backend has no data for them (see section 3.8).
- Image **upload** and storage (S3, blob, resizing). Products get an image **URL** that the admin pastes. Upload is a later feature.
- Multiple images per product, galleries and thumbnails.
- Dark mode. The app stays light-only (`ui-context.md`).
- Replacing react-bootstrap or Bootstrap. We theme them.
- Copying third-party branding. The board is a *style* reference only. The logo is the FStore brand, and no Nike logo, name or product names are used.
- Gateway, event, Basket, Order, Payment or Identity changes. The only backend change is the Catalog image URL (section 4.0).

### Prerequisites

- Spec 07 is done (route guards, clean `index.css`). It is.
- None. Questions are answered in section 6.

## 3. Target Design

### 3.1 Colour tokens

Defined once in `src/styles/tokens.css` (imported in `main.tsx` after Bootstrap), and mapped onto Bootstrap's CSS variables
so react-bootstrap components pick them up.

| Role | CSS variable | Value | Bootstrap mapping |
| --- | --- | --- | --- |
| Primary (accent, sale, errors on CTA) | `--accent-primary` | `#E10600` | `--bs-danger`, link hover |
| Ink (text, primary button) | `--ink` | `#111111` | `--bs-body-color`, `--bs-dark` |
| Page background | `--bg-base` | `#F7F1E9` | `--bs-body-bg` |
| Surface (cards, panels, inputs) | `--bg-surface` | `#EDE3DB` | `--bs-tertiary-bg` |
| Raised surface (forms, cards on the page) | `--bg-raised` | `#FFFFFF` | `--bs-white` |
| Secondary text | `--text-muted` | `#6B7280` | `--bs-secondary-color` |
| Success | `--state-success` | `#2F6B3A` | `--bs-success` |
| Warning | `--state-warning` | `#F6A21A` | `--bs-warning` |
| Info | `--state-info` | `#2563EB` | `--bs-info`, `--bs-primary` for links |
| Sale | `--state-sale` | `#FF6B6B` | none (sale badge, struck price) |
| Border | `--border-default` | `#E5E7EB` | `--bs-border-color` |

Notes:
- The "Primary" red is the *brand accent*. Primary **buttons** are black (`--ink`), as on the board. Red is for sale
  badges, the cart count, the active-state accent and destructive actions.
- `Surface` (`#EDE3DB`) on `Background` (`#F7F1E9`) is a very low contrast pair. It is only for fills (chips, image
  placeholders), never for text or borders.
- Check `#6B7280` text on `#F7F1E9` (about 4.4:1). It's only allowed for 14px+ secondary text, and the large muted
  text must pass AA. If a check fails during U1, darken the token (record it in the tracker), don't ignore it.
- Order status badge variants (`ui-context.md`) keep their meaning and are re-mapped to the new tokens (3.6).

### 3.2 Typography

| Role | Spec |
| --- | --- |
| Family | `Helvetica Now` is a commercial font, so it is **not** bundled. Use `--sans: 'Helvetica Neue', Helvetica, 'Inter', Arial, sans-serif`, and self-host Inter (via `@fontsource/inter`, Q2) as the guaranteed fallback so the look is the same on every OS |
| Scale (size/line-height) | Display `56/64`, H1 `40/48`, H2 `32/40`, H3 `24/32`, Body `16/24`, Small `14/20`, Caption `12/16` |
| Weights | Headings 700, product names uppercase 600, body 400 |
| Mobile | Display and H1 step down to `36/44` and `28/36` below `768px` |

Implemented as `--fs-*` / `--lh-*` variables plus `.display`, `.h1`... utility classes. Prefer Bootstrap's `fs-*` for one-off sizes.

### 3.3 Radius, elevation, spacing

- Buttons, inputs, chips: `--radius-sm: 8px`. Cards and panels: `--radius-md: 12px`. Pills (filters, badges, size chips): `999px`. Thumbnails and images: `12px`.
- Elevation is minimal: cards use a 1px `--border-default` border and no shadow at rest. A soft shadow appears on hover for clickable cards.
- Spacing stays on Bootstrap's 4/8 scale (`p-3`, `gap-3`...).
- Page container: max width `1280px`, `py-4` desktop, `py-3` mobile.

### 3.4 Components (react-bootstrap themed via CSS, thin wrappers only where needed)

**Buttons** (`src/styles/buttons.css`, theming `Button`)
- Primary: black fill, white text, height 48px for CTAs, `sm` stays compact. Add-to-cart style: an icon on the left and an optional chevron on the right.
- Secondary: white fill, 1px `--border-default`, black text. (Replaces `outline-secondary`.)
- Icon button: 44x44 square, bordered. Active/filled variant is black with white icon.
- States: Hover lightens black by about 15%, Pressed lightens a bit more, Disabled uses `#D1D5DB` fill and `#9CA3AF` text with `cursor: not-allowed`. Focus ring: 2px `--state-info` offset 2px. Never remove the outline without a replacement.
- `Spinner` and "Adding..." labels stay as they are today.

**Inputs** (`Form.Control`, `Form.Select`)
- White fill, 1px `--border-default`, radius 8px, height 48px, placeholder `--text-muted`, leading icon where it helps (search), password field with a show/hide toggle.
- Focus: border `--ink` plus the focus ring. Error: border `--accent-primary` and the field message below it (ProblemDetails `errors` stay wired as today).
- The quantity stepper (`- 1 +`) on the cart page uses the board's segmented control look.

**Badges** (`Badge`)
- Rounded 6px rectangles with a tinted background and a strong text colour of the same hue: New release (red), % Off (sale red, tinted), Limited (grey), In stock (green), Bestseller (blue). Only the ones the data supports are used (3.8).

**Header**
- White bar on the page background, bottom border, no dark navbar. FStore wordmark/icon on the left. Links are uppercase 13px, 600, letter-spaced, the active route shown with a black underline. Right side: cart icon with a red count dot/pill, account icon (menu with Orders, Admin Panel for admins, Logout).
- Signed-out: Login (secondary) and Register (primary) buttons.
- Collapses to a hamburger below `lg`, links stack full width with 44px tap targets.
- Breadcrumb under the header on product detail and order detail (`Home / Category / Product`), using the board's muted style.

**Filter pills** (`ProductListPage`)
- Categories become a row of pill buttons: `All` plus one pill per category, selected = black fill / white text, others white with border. Horizontally scrollable on mobile, no wrapping.
- Search keeps the debounced behaviour. The price range slider (`rc-slider`) is restyled with the tokens (black handle, `--border-default` rail).

**Product card** (`ProductCard`)
- Image area on top (`aspect-ratio: 4 / 3`, radius 12px, `--bg-surface` background, a centred icon as the placeholder). Name uppercase 600 14px, category caption, price `fs-5 fw-bold`. Sale price styling is not built (Q3). The tokens exist for later.
- The image comes from `product.imageUrl` (`<img loading="lazy">`, `object-fit: cover`, descriptive `alt` = product name). If the URL is missing or fails to load (`onError`), the placeholder shows instead. A round 40px add-to-cart icon button overlays the bottom-right corner of the image (the board's pattern). It keeps the current handler, the pending state and the `disabled` rule for out-of-stock products. Keep an accessible name, `aria-label="Add {name} to cart"`.
- The whole card links to `/products/:id`. The `Details` button is removed, so the existing `ProductCard.test.tsx` has to be updated in the same unit.
- Out-of-stock: the image is dimmed and an "Out of stock" grey badge is shown.
- Grid: 1 column under 576px, 2 under 992px, 3 to 4 above, `gap-4`.

**Tables and lists** (cart, orders, admin): keep `Table`, but with a transparent header row, an uppercase caption heading, `--border-default` row dividers and no zebra striping. Totals use `fw-bold`.

**Order status badges** (`features/order/orderStatus.tsx`): same status-to-meaning mapping as today, restyled as tinted badges from 3.1. The mapping table in `ui-context.md` doesn't change.

### 3.5 Icons

FontAwesome Free stays (no new icon dependency). Use the `fa-regular` / `fa-solid` set closest to the board's 24px line icons: `magnifying-glass`, `user`, `bag-shopping`, `heart` (only if the wishlist ever exists), `chevron-*`, `plus`, `minus`, `xmark`, `truck`, `shield-halved`, `star`. Icons are decorative, so use `aria-hidden="true"` unless the icon is the only content of a button.

### 3.6 Page-by-page scope

| Page | Changes |
| --- | --- |
| Home / product list | New header, hero-less intro line, filter pills, price range, new product cards, pagination restyled as pills |
| Product detail | Breadcrumb, large image area, name/price, stock badge, quantity stepper, black "Add to Cart" CTA with icon |
| Cart | Table restyle, stepper, summary panel (raised surface), black "Checkout" CTA |
| Checkout / success | Form inputs per 3.4, summary panel, a success state with the green token and a link to the order |
| Orders / order detail | Table restyle, status badges, breadcrumb, danger button for "Cancel Order" |
| Login / register | Centred raised card (max width 420px), new inputs, password toggle |
| Admin products / form | Same table and form styles. No layout redesign |

### 3.7 Accessibility and responsive rules

- Text contrast AA (4.5:1 body, 3:1 large text and UI components). Don't convey state by colour alone (badges keep their text).
- Visible keyboard focus on every interactive element, tap targets 44px minimum on touch widths.
- Breakpoints are Bootstrap's. Check 360, 768, 1024 and 1440px.
- Respect `prefers-reduced-motion`: hover transitions are 150ms and are removed under that setting.

### 3.8 What the board shows that we do not build

| Board element | Decision |
| --- | --- |
| Colour and size selectors, 3D view, thumbnails strip | Not built. Catalog has one image per product and no variant data |
| Star ratings, "16% OFF", "NEW", "Bestseller", "Customizable" badges | Not built for now (Q3). They need Catalog fields first. Only "In stock", "Out of stock" and order status badges are real today |
| Heart, share, bookmark, "Save Design" | Not built (no wishlist feature) |
| Men / Women / Kids / Customize / Membership nav | Replaced by the real routes. Category pills are the category navigation |

## 4. Changes (units are in section 7)

### 4.0 Catalog product images (backend, `src/Services/Catalog`)
- **Domain (C1):** `Product.ImageUrl` (`string?`, max 2048). `Create`/`Update` take the value. Nullable, so existing rows stay valid. **One new EF migration in its own unit**. Don't edit applied migrations.
- **Application/API (C2):** add `ImageUrl` to `CreateProductCommand`, `UpdateProductCommand` and `ProductDto` (additive, so existing clients keep working). The validators accept null/empty, or an absolute `http`/`https` URL up to 2048 characters (reject `javascript:`, `data:` and relative paths). Handlers pass it through to the entity.
- No event contract changes: `ProductPriceChangedEvent` and `ProductDeletedEvent` don't carry images. Basket keeps its own name and price snapshot and doesn't need the image.
- Tests: validator cases (valid, empty, bad scheme, too long), create/update handler tests, and a Catalog integration test that a created product returns its `imageUrl`.
- Seed data (if any) gets sample image URLs from a placeholder-safe source. No third-party-owned photos are committed.

### 4.1 Tokens and base styles (`src/Apps/FStore.Web/src`)
- Add `styles/tokens.css` (3.1 to 3.3) and `styles/theme.css` (Bootstrap variable mapping, base typography, focus ring, reduced motion). Import after Bootstrap in `main.tsx`.
- Add `@fontsource/inter` (the only new dependency, Q2) and load the 400, 600 and 700 weights only.
- `index.css` keeps only what is not covered by the theme.

### 4.2 Shared components
- `shared/Header.tsx` and `shared/Layout.tsx` (3.4). Keep `useAuth`, the basket count query and logout behaviour exactly as they are.
- A small `shared/PageHeader.tsx` (title, optional breadcrumb) used by the pages that need a breadcrumb.

### 4.3 Product list, card, filters
- `ProductCard.tsx`, `ProductListPage.tsx`, `PriceRangeFilter.tsx`, `ProductDetailPage.tsx`.
- `features/product/ProductImage.tsx`: renders `src` with the placeholder fallback (missing or `onError`). `api/catalog.ts` `Product` gets `imageUrl?: string | null`.
- `ProductFormPage.tsx` (admin) gets an "Image URL" field with a live preview. Field errors come from ProblemDetails as today.

### 4.4 Remaining pages
- Cart, checkout, success, orders, order detail, login, register, admin pages (3.6). Markup and class changes only. No hook, query key, route or API change.

### 4.5 Context docs
- Update `ui-context.md` (theme, colour table, typography, radius, header, product grid, buttons, badges, icons) and `progress-tracker.md`. Remove the "Bootstrap defaults, dark navbar, light-only, no hex" wording that this spec replaces (token hex values now live only in `tokens.css`, and `ui-context.md` mirrors the table).

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Theme Bootstrap through CSS variables, keep react-bootstrap | Smallest change, all existing components and tests keep working |
| D2 | Black primary buttons, red as accent only | Matches the board, and keeps red meaningful (sale, count, destructive) |
| D3 | Don't bundle Helvetica Now. Use Helvetica Neue with Inter as the self-hosted fallback | Helvetica Now is a paid font, and Inter is free and visually close |
| D4 | Only build what the data supports (3.8) | The board shows features with no backend. Fake badges and ratings would be misleading |
| D5 | The product card is a single link with an icon add button | Matches the board, bigger tap target, fewer buttons per card |
| D6 | No Nike branding or product names | The board is a style reference only |
| D7 | Catalog image URL is its own backend units (C1 migration, C2 API) before any frontend unit | `ai-workflow-rules.md`: backend and frontend are separate units, in that order, and migrations stand alone |
| D8 | Images are a pasted URL, not an upload | Smallest change that shows pictures. No file storage to secure and operate on the VPS yet |
| D9 | Warm background site-wide, white raised panels for forms and tables | Answer to Q5 |
| D10 | Keep the `fa-shop` icon plus wordmark as the logo | Answer to Q4 |

## 6. Questions (answered)

1. **Product images:** yes, change the Catalog backend so cards show pictures (section 4.0, units C1 and C2). Scope: an image URL, not upload (D8).
2. **Font:** yes, add `@fontsource/inter` (the `package.json` and lock change is allowed for this spec).
3. **Sale / NEW / rating badges:** not now. Only "In stock", "Out of stock" and order status badges.
4. **Logo:** keep the `fa-shop` icon with the wordmark.
5. **Background:** warm site-wide, white panels for forms and tables.
6. **Admin pages:** same restyle as the rest of the site.

Assumption to confirm during review: the image URL may point to any host. To restrict it to your own CDN later, add an allow-list option in Catalog (typed options, `ValidateOnStart`) and a CSP `img-src` in nginx.

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| C1 | Catalog domain: `Product.ImageUrl`, entity configuration, **one new EF migration** (4.0) | `dotnet build FStore.slnx`. Catalog unit tests pass. The migration applies to a fresh and an existing DB, and existing rows get `NULL` |
| C2 | Catalog application/API: command, DTO and validator changes, tests (4.0) | `dotnet test FStore.slnx` passes. Through the gateway: create a product with an `imageUrl`, `GET` returns it, a `javascript:` URL gets a 400 ProblemDetails |
| U1 | Tokens, theme, Inter font, base typography, buttons, inputs, badges (4.1) | Lint, tests and build pass. The contrast check in 3.1 passes. The login page shows all control states |
| U2 | Header, layout, `PageHeader` and breadcrumbs (4.2) | Tests pass. Manual check signed out, as a customer and as an admin, at 360 and 1280px. The hamburger works |
| U3 | `ProductCard`, `ProductImage`, `api/catalog.ts` type, list page, filter pills, price range, product detail (4.3), and the `ProductCard.test.tsx` update | Tests pass. Add to cart, out of stock, category filter and search still work. A broken image URL shows the placeholder |
| U4 | Cart, checkout, success, orders, order detail, login, register (4.4) | Tests pass. One full checkout through the UI looks right and behaves as before |
| U5 | Admin pages restyle and the Image URL field with preview (4.3, 4.4) | Tests pass. Create and edit a product with an image from the UI, and the card shows it |
| U6 | Docs (4.5) and a final visual pass | All checks in section 9 pass |

C1 and C2 are Catalog only (the migration stays in C1). U1 to U5 are frontend only, and U6 is docs only, so no unit mixes boundaries. Each unit leaves the app in a working state. `imageUrl` is optional in the TypeScript type, so the frontend doesn't break if it runs against an older Catalog.

## 8. Tests

- Existing suites must stay green. Selectors based on visible text or roles keep working. Update only the tests whose markup changes on purpose (`ProductCard.test.tsx`: the `Details` button is gone, so assert the link to `/products/:id` and the add button by its `aria-label`).
- Catalog tests are listed in 4.0.
- New tests:
  - `ProductCard`: shows the image placeholder, the out-of-stock badge and a disabled add button when stock is 0.
  - `Header`: signed-out shows Login and Register, signed-in shows the cart count and an account menu, non-admins don't see Admin Panel.
  - `ProductListPage`: selecting a category pill filters the list, and `All` clears it.
  - `orderStatus`: every status renders its label.
- No snapshot tests (they would lock in class names).
- **Manual (browser):** home, product detail, cart, checkout, orders, login, register and admin, each at 360, 768 and 1440px. Tab through every page to check the focus ring. Check the keyboard-only path for add to cart.

## 9. Verification (end to end)

1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass (Catalog changed). In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass.
2. `docker compose up -d --build`, open `http://localhost:5173`, and run the manual pass in section 8.
3. One successful checkout through the UI still reaches `Paid`, and an order over $10,000 still ends `Cancelled`.
4. `git grep -nE "#[0-9A-Fa-f]{6}" -- src/Apps/FStore.Web/src ':!*.test.*' ':!src/Apps/FStore.Web/src/styles/tokens.css'` finds no hard-coded colours.
5. A Lighthouse accessibility run on the home, cart and login pages scores 90 or more.
6. `git diff --stat` shows only `src/Services/Catalog`, `tests/FStore.Catalog.*`, `src/Apps/FStore.Web`, `context/` and `docs/project-plan.md`.
7. An existing database upgrades cleanly: old products show the placeholder, and a product edited with an image URL shows its picture.

## 10. Docs to update when done

- `context/ui-context.md`: replace the Theme, Colors, Typography, Border Radius, Navbar, Product grid and Icons sections with the new design.
- `context/architecture.md`: the Catalog `Product` has an optional `ImageUrl`.
- `context/progress-tracker.md`: add C1, C2, U1 to U6 to Completed, record D1 to D7, and note the follow-ups (image upload/storage, sale/new/rating data).
- `README.md`: only if screenshots or setup steps change (probably not).
- `CLAUDE.md`: no change expected.

## 11. Definition of Done

- [ ] Units C1, C2 and U1 to U6 complete, and every test in section 8 passes.
- [ ] `npm run lint`, `npm run test -- --run` and `npm run build` pass.
- [ ] All scenarios in section 9 pass, including the colour grep and the accessibility check.
- [ ] No behaviour, route or query key changed, and the only API change is the additive `imageUrl` on Catalog products.
- [ ] `ui-context.md` describes the new design and the tracker is up to date.
