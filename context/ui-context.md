# UI Context

## Theme

A clean, conventional storefront built on Bootstrap 5. The pages are light, with a dark top navbar (`bg="dark"`).
Bootstrap's default palette carries meaning: primary for main actions, danger for errors and cart counts,
warning for admin links, secondary for disabled or out-of-stock items. `index.css` sets
`color-scheme: light dark` with dark-mode variables, but Bootstrap components render light. Treat the app as
**light-only** until dark mode is designed on purpose.
The leftover Vite starter styles in `index.css` (`#root` fixed 1126px width with `text-align: center`, `.hero`,
`#next-steps`, `.counter`) aren't part of the design. Remove them in Phase 4.

## Colors

Use Bootstrap theme colours (`variant`/`bg` props, `text-*`/`bg-*` utilities) for components. Write custom CSS
only with these tokens. Keep the `index.css` variables, renamed to this list once the Vite leftovers are cleaned up.
Never hard-code hex values in components.

| Role            | CSS Variable       | Value                                |
| --------------- | ------------------ | ------------------------------------ |
| Page background | `--bg-base`        | `#ffffff` (Bootstrap `--bs-body-bg`) |
| Surface         | `--bg-surface`     | `#f8f9fa` (Bootstrap `light`)        |
| Primary text    | `--text-primary`   | `#212529` (Bootstrap `--bs-body-color`) |
| Muted text      | `--text-muted`     | `#6c757d` (Bootstrap `secondary`)    |
| Primary accent  | `--accent-primary` | `#0d6efd` (Bootstrap `primary`)      |
| Border          | `--border-default` | `#dee2e6` (Bootstrap `--bs-border-color`) |
| Error           | `--state-error`    | `#dc3545` (Bootstrap `danger`)       |
| Success         | `--state-success`  | `#198754` (Bootstrap `success`)      |

Order status badges map to Bootstrap variants:
- `Pending`: `secondary`
- `StockReserved`: `info`
- `Paid` / `Confirmed`: `success`
- `Shipped`: `primary`
- `Delivered`: `dark`
- `Cancelled`: `danger`

## Typography

| Role      | Font                                         | Variable  |
| --------- | -------------------------------------------- | --------- |
| UI text   | `system-ui, 'Segoe UI', Roboto, sans-serif`  | `--sans`  |
| Headings  | Same stack as UI text                        | `--heading` |
| Code/mono | `ui-monospace, Consolas, monospace`          | `--mono`  |

Use Bootstrap type utilities (`fs-*`, `fw-bold`, `small`, `text-muted`) rather than custom font sizes.
Prices: `fs-5 fw-bold`, formatted `$X.XX` (`toFixed(2)`). There's a single currency (USD).

## Border Radius

| Context           | Class                                    |
| ----------------- | ---------------------------------------- |
| Inline / small UI | `rounded` (Bootstrap default, badges use `pill`) |
| Cards / panels    | `rounded` with `shadow-sm` (`Card` default) |
| Modals / overlays | react-bootstrap `Modal` default (`rounded-3`) |

## Component Library

react-bootstrap 2 on top of Bootstrap 5.3. Use react-bootstrap components (`Navbar`, `Container`, `Card`,
`Button`, `Badge`, `Form`, `Table`, `Modal`, `Alert`, `Spinner`, `Pagination`) before writing custom markup.
`rc-slider` is used for the price-range filter (`features/product/PriceRangeFilter.tsx`).
Shared building blocks go in `src/shared/`: `Layout`, `Header`, and the `ProtectedRoute` / `AdminRoute` guards.

### Route guards

- `ProtectedRoute` and `AdminRoute` are layout routes (`<Outlet />`) in `src/shared/ProtectedRoute.tsx`. They are a UX convenience; the gateway and services still enforce auth.
- Signed-in only: `/cart`, `/checkout`, `/checkout/success`, `/orders`, `/orders/:id`. Admin only: `/admin/*`. Public: `/`, `/products/:id`, `/login`, `/register`.
- Signed out goes to `/login` with `state.from`. `LoginPage` returns there after sign-in (`shared/returnPath.ts`: only an in-app path, never `//host` or a full URL), default `/`.
- A signed-in non-admin on `/admin/*` is redirected to `/` (no 403 page). The `Header` hides the Admin link for non-admins.
- While `AuthContext` is doing the silent refresh (`isLoading`) a spinner is shown and nothing redirects, so a reload on `/orders` stays on `/orders`.
- The order detail page shows `Cancel Order` (after a confirm) only for `Pending`, `StockReserved`, `Paid` and `Confirmed` (`features/order/orderRules.ts`). Status badges come from `features/order/orderStatus.tsx`.

## Layout Patterns

- **Page shell:** `Layout` = `Header` + `<Container className="py-4">`. Every route renders inside it.
- **Navbar:** a dark, collapsible react-bootstrap `Navbar` with the brand (`fa-shop` + "FStore") on the left and links on the right (`ms-auto`):
  - logged-out users see Login and Register;
  - logged-in users see Orders, Cart (with a `danger` pill badge for the item count), their email and a Logout button;
  - Admins also see the "Admin Panel" link in `text-warning`.
- **Product grid:** a responsive grid of `ProductCard`s (`Card h-100 shadow-sm`, the body a flex column). The footer row holds the price on the left and `Details` (`outline-secondary`) and `Add to Cart` (`primary`) buttons on the right, both `size="sm"`. Out-of-stock products get a `secondary` badge, and the add button is disabled.
- **Filters:** search, category and price range above the grid, with pagination below.
- **Cart / orders / admin lists:** use a `Table` with a totals row or summary. Actions use `size="sm"` buttons.
- **Session:** the access token lives only in memory (`api/session.ts`), never in `localStorage`/`sessionStorage`. On first paint `AuthProvider` calls `POST /identity/api/auth/refresh` and shows a centred spinner until it finishes, so a reload doesn't flash the login page. A 401 from a non-auth endpoint starts one shared refresh and retries each failed request once. A confirmed refresh 401 clears the session and redirects to `/login`; network and service errors propagate without clearing the token or redirecting, so callers can retry. Logout invalidates pending refresh results and clears local state immediately.
- **Forms (login, register, checkout, product form):** a single-column react-bootstrap `Form`. Field-level validation errors come from ProblemDetails `errors`. A submit button shows a pending label ("Adding...", "Placing order...") and is disabled while the request runs.
- **Async states:** every data view shows a `Spinner` while loading, an `Alert variant="danger"` on error and an empty-state message when there's no data.
- **Checkout result:** checkout is asynchronous (saga). The success page says the order is being processed, and the order detail page shows the live status badge.

## Icons

FontAwesome Free 7 via CSS classes (`<i className="fa-solid fa-...">`). Use solid icons by default, with `me-2`
spacing before text. Don't use inline SVG icon sets.
