# UI Context

## Theme

Light-only storefront from the spec 08 design system, built as a theme over react-bootstrap / Bootstrap 5.
Warm off-white page (`--bg-base`), white raised panels for forms and tables, **black primary buttons**, red as
the accent only (cart count, destructive actions, errors, future sale badges). No dark mode.
All tokens live in `src/styles/tokens.css` and are mapped onto Bootstrap's CSS variables in `styles/theme.css`
(also `buttons.css`, `forms.css`, `badges.css`, `components.css`). Components use tokens and Bootstrap
utilities, never raw hex (`git grep -nE "#[0-9A-Fa-f]{6}"` outside `tokens.css` and tests finds only the unused starter SVGs and the generated product images). **The one exception:** `public/images/products/*.svg` use literal colours, because an image cannot read CSS tokens. They are generated artwork (`scripts/generate-product-images.mjs`, run by hand, output committed; no scripts or external references; no licence to track).

Demo catalogue (spec 09, `SEED_DEMO_DATA=true`): 20 products whose images come from `{SEED_IMAGE_BASE_URL}/<slug>.svg`. Examples of each state: Foam Roller has no image (placeholder icon), Studio Sandal is out of stock, Leather Belt has 3 left, Pro Squat Rack costs $10,500 (the mock payment declines it). CSP `img-src` is `'self' data:` plus `IMAGE_ORIGINS` (`https:` when unset); `data:` stays for the placeholder icon.

## Colors

| Role                      | CSS Variable             | Value     |
| ------------------------- | ------------------------ | --------- |
| Accent (cart count, sale) | `--accent-primary`       | `#E10600` |
| Accent as text            | `--accent-primary-strong`| `#C20500` (AA on the page background) |
| Ink (text, primary button)| `--ink`                  | `#111111` |
| Page background           | `--bg-base`              | `#F7F1E9` |
| Surface (fills only)      | `--bg-surface`           | `#EDE3DB` |
| Raised surface            | `--bg-raised`            | `#FFFFFF` |
| Muted text                | `--text-muted`           | `#5B6270` (darkened from `#6B7280`, which was 4.31:1 on the page) |
| Success / Warning / Info  | `--state-success` / `--state-warning` / `--state-info` | `#2F6B3A` / `#F6A21A` / `#2563EB` |
| Sale (not used yet)       | `--state-sale`           | `#FF6B6B` |
| Border                    | `--border-default`       | `#E5E7EB` |

Badges are tinted (`--tint-*`) with a strong text colour. Order status badges map to Bootstrap variants
(themed in `badges.css`):
- `Pending`: `secondary`
- `StockReserved`: `info`
- `Paid` / `Confirmed`: `success`
- `Shipped`: `primary`
- `Delivered`: `dark`
- `Cancelled`: `danger`

Out of stock and order status badges exist. The product page shows "Only N left" (text in `--warning-text`, no badge) for 1 to `LOW_STOCK_THRESHOLD` (5, `features/product/stock.ts`) units and nothing above that. A sale shows as the sale price (`--sale-text`, a darker red than `--state-sale`, which is 2.7:1 on the page) with the regular price struck through (`PriceTag`, on cards and the detail page); there is no "-20%" badge. New and rating badges need Catalog data (reviews) first.

## Typography

`--sans: 'Helvetica Neue', Helvetica, 'Inter', Arial, sans-serif`; Inter (400/600/700) is self-hosted through
`@fontsource/inter` so every OS looks the same. Scale (size/line-height): Display 56/64, H1 40/48, H2 32/40, H3 24/32,
Body 16/24, Small 14/20, Caption 12/16 (Display and H1 are 36/44 and 28/36 under 768px). Headings 700, product names
uppercase 600. Prices: `fs-5 fw-bold`, `$X.XX` (`toFixed(2)`), single currency (USD).

## Border Radius, elevation

Buttons, inputs: 8px (`--radius-sm`). Cards, panels, product images: 12px (`--radius-md`). Badges 6px, filter pills and
status pills 999px. Cards have a 1px border and no shadow at rest; clickable product images get a soft shadow on hover.
Transitions are 150ms and are removed under `prefers-reduced-motion`.

## Component Library

react-bootstrap 2 on top of Bootstrap 5.3. Use react-bootstrap components (`Navbar`, `Container`, `Card`,
`Button`, `Badge`, `Form`, `Table`, `Modal`, `Alert`, `Spinner`, `Pagination`) before writing custom markup.
`rc-slider` is used for the price-range filter (`features/product/PriceRangeFilter.tsx`).
Shared building blocks go in `src/shared/`: `Layout`, `Header`, and the `ProtectedRoute` / `VendorRoute` / `AdminRoute` guards.

### Route guards

- `ProtectedRoute` (signed in), `VendorRoute` (Vendor or Admin) and `AdminRoute` (Admin) are layout routes (`<Outlet />`) in `src/shared/ProtectedRoute.tsx`. They are a UX convenience; the gateway and services still enforce auth. Roles come from the in-memory access token through `useAuth()` (`roles`, `isAdmin`, `isVendor`), never from storage.
- Signed-in only: `/cart`, `/checkout`, `/checkout/success`, `/orders`, `/orders/:id`. Vendor or Admin: `/admin/products`, `/admin/products/create`, `/admin/products/edit/:id`. Admin only: `/admin/orders*` and `/admin/users`. Public: `/`, `/products/:id`, `/login`, `/register`.
- Signed out goes to `/login` with `state.from`. `LoginPage` returns there after sign-in (`shared/returnPath.ts`: only an in-app path, never `//host` or a full URL), default `/`.
- A signed-in user without the role on `/admin/*` is redirected to `/` (no 403 page; spec 16 Q2). The `Header` shows only what the role may use: **Manage products** (Vendor or Admin), **Manage orders** and **Manage users** (Admin), in the nav and the account menu. They carry the "Manage" prefix so they are not confused with the shop and the customer's own **Orders**; a Vendor who is also a Customer keeps cart, checkout and Orders. `AdminNav` chips follow the same rule (a Vendor sees only Products).
- While `AuthContext` is doing the silent refresh (`isLoading`) a spinner is shown and nothing redirects, so a reload on `/orders` stays on `/orders`.
- The order detail page shows `Cancel Order` (after a confirm) only for `Pending`, `StockReserved`, `Paid` and `Confirmed` (`features/order/orderRules.ts`). Status badges come from `features/order/orderStatus.tsx`.

### Admin orders (spec 12)

- `AdminNav` (chips Products / Orders) tops the admin pages. `/admin/orders` (`AdminOrderListPage`): status chips (All plus the six statuses; the filter and page live in the URL as `?status=&page=`), a table (order, customer, date, items, total, `OrderStatusBadge`, Open) and pagination. `/admin/orders/:id` (`AdminOrderDetailPage`): items, customer, dates, address, notes, the cancellation reason, and one primary button in the summary card: **Ship order** for `Paid` / `Confirmed`, **Mark delivered** for `Shipped`, none otherwise. The button is disabled while the request runs and one click sends one request. A 409 shows the server message in an alert and the order reloads.
- Hooks are in `features/admin/hooks.ts` (`useAdminOrders`, `useAdminOrder`, `useShipOrder`, `useDeliverOrder`); keys are `['admin-orders', userId, ...]` and `['admin-order', userId, id]`. A mutation also invalidates the customer keys `['orders']` and `['order']`.
- A customer sees "Reason for cancellation: ..." on a cancelled order's detail page and the reason under the badge in the order history.

### Admin users and vendor views (spec 16)

- `/admin/users` (`features/admin/users/AdminUsersPage`): a search box (submit), a role filter, a table (name, email, role badges, Active/Locked badge, created, actions) and pagination; search, role and page live in the URL (`?search=&role=&page=`). Loading spinner, a danger alert on an error (a specific one for 403) and an empty state.
- **Edit roles** opens one modal with `Customer`, `Admin`, `Vendor` checkboxes and saves the whole set with one `PUT`. Save is disabled until something changes and while no role is checked. **Lock / Unlock** ask for confirmation. A 4xx shows the server's message inside the modal. On the signed-in admin's own row Lock is disabled and the `Admin` box is checked and disabled (tooltip via `title`); `Customer` and `Vendor` stay editable. Saving a change to your own roles signs you out and goes to `/login` with a message (`LoginPage` shows `location.state.message` as an info alert), because the server ended your refresh sessions (spec 14). Any other 401 after a role change ends in the existing refresh-failure path (`client.ts` goes to `/login`).
- Hooks: `features/admin/users/hooks.ts` (`useUsers`, `useUser`, `useSetUserRoles`, `useLockUser`, `useUnlockUser`; keys `['admin-users', userId, ...]` and `['admin-user', userId, id]`, both invalidated after a mutation, also on a 409). `features/admin/hooks.ts` gained `useAdminProducts` (Admin: the full list; Vendor: `GET /products/mine`), `useCanChangeProduct`, `useOwnerLabel`, `useVendorOptions` and `useAssignProductOwner`.
- **Vendor product views:** the product list shows Edit and Delete only to an Admin, or to a Vendor on a product whose `ownerId` is theirs; a delete refused by the server shows its message in the modal. An Admin also sees an **Owner** column ("Unowned", "You", the vendor's name from the Vendor users list, or the raw id when not in that list; the list holds up to 50 vendors). The edit page shows an **Owner** card to Admins only: a picker of `Vendor` users, **Assign owner** and **Clear owner**. The create form sends no owner.

## Layout Patterns

- **Gallery (product detail):** `ProductGallery` shows one large 4:3 image and, with more than one image, a strip of 72px thumbnail buttons (`aria-label="Show image N of M"`, `aria-pressed`, keyboard focusable, focus ring). The main image's `alt` is the name plus "(image N of M)". A broken image falls back to the placeholder per image. Add to cart is disabled at stock 0.
- **Sort and URL state:** a "Sort by" select above the grid (Newest, Name, Price low to high, Price high to low). It lives in the URL (`?sort=priceAsc`, omitted for the default, an unknown value is ignored) so a reload keeps it, and changing it resets to page 1. The other filters are still component state.
- **404 and empty cart:** `NotFoundPage` for unknown routes (public, no auth), with a "Back to home" button. An empty cart shows an icon, one sentence and a "Continue shopping" button.
- **Page titles:** `usePageTitle(title, description?)` (`shared/usePageTitle.ts`) sets `document.title` to `"<title> | FStore"` and the meta description, and restores the previous values on unmount. Every page calls it; product detail uses the product name and the first 150 characters of its description. `index.html` holds the static defaults and Open Graph tags (client-side only: crawlers that do not run JavaScript see just those).
- **Admin product form:** optional sale price (must be below the price) and four optional additional-image URL fields, checked client-side like the validators.
- **Page shell:** `Layout` = `Header` + `<Container className="page-container py-3 py-lg-4">` (max 1280px). Every route renders inside it; pages do not add their own `Container`. `PageHeader` renders the breadcrumb (product detail, order detail, admin form).
- **Header:** white-on-page bar with a bottom border (no dark navbar), `fa-shop` + "FStore" wordmark left, uppercase 13px links (Shop, Orders, then Manage products / orders / users by role; the active route has a black underline). Right side: cart icon button with a red count dot, and an account menu (email, Orders, the same Manage links by role, Logout). Signed out: Login (secondary) and Register (primary) buttons. Collapses to a hamburger below `lg`.
- **Product grid:** 1 column under 576px, 2 under 1200px, 3 above, `g-4`. `ProductCard` is an image (`ProductImage`, 4:3, placeholder icon when `imageUrl` is missing or fails to load) plus an uppercase name, category caption and price. The whole card links to `/products/:id`; a round 40px black icon button over the image adds to cart (`aria-label="Add {name} to cart"`, disabled when out of stock). Out of stock dims the image and shows a grey badge.
- **Filters:** search (with icon), a row of category pills (`All` + one per category, selected = black, horizontally scrollable) and a price-range slider in a panel, with pill pagination below.
- **Cart / orders / admin lists:** use a `Table` with a totals row or summary. Actions use `size="sm"` buttons.
- **Session:** the access token lives only in memory (`api/session.ts`), never in `localStorage`/`sessionStorage`. On first paint `AuthProvider` calls `POST /identity/api/auth/refresh` and shows a centred spinner until it finishes, so a reload doesn't flash the login page. A 401 from a non-auth endpoint starts one shared refresh and retries each failed request once. A confirmed refresh 401 clears the session and redirects to `/login`; network and service errors propagate without clearing the token or redirecting, so callers can retry. Logout invalidates pending refresh results and clears local state immediately.
- **Forms (login, register, checkout, product form):** a single-column react-bootstrap `Form`. Field-level validation errors come from ProblemDetails `errors`. A submit button shows a pending label ("Adding...", "Placing order...") and is disabled while the request runs.
- **Async states:** every data view shows a `Spinner` while loading, an `Alert variant="danger"` on error and an empty-state message when there's no data.
- **Checkout result:** checkout is asynchronous (saga). The success page says the order is being processed, and the order detail page shows the live status badge.

## Icons

FontAwesome Free 7 via CSS classes (`<i className="fa-solid fa-..." aria-hidden="true">`). Icons are decorative unless they
are the only content of a button (then the button has an `aria-label`). Don't use inline SVG icon sets.

## Accessibility

Visible focus ring on every interactive element (2px `--state-info`), tap targets 44px minimum, AA contrast, state is
never colour-only (badges keep their text). The login/register password field has a show/hide toggle.
