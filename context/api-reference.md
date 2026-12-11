# API Reference

Every endpoint through the gateway (`http://localhost:5000` in dev). The gateway strips the service prefix, so `GET /catalog/api/products` reaches Catalog's `GET /api/products`. Errors are `application/problem+json` (with `traceId`, and an `error` field the frontend reads). Services also enforce auth themselves; the gateway policy is the first check. Orders are created only by the checkout saga: there is no `POST /api/orders`.

Policies: **anonymous**, **Authenticated** (any valid token), **AdminOnly** (`role` claim `Admin`), **VendorOrAdmin**, **ServiceOnly** and one policy per permission (`products.create`, `products.edit.own`, `products.edit.any`, `products.delete.own`, `products.delete.any`, `orders.manage`, `users.manage`). Roles are `Customer`, `Admin` and `Vendor`; a token carries one `role` claim per role, and a role maps to permissions in `FStore.Common` `RolePermissions` (Admin all, Vendor create/edit-own/delete-own on products, Customer none). `users.manage` guards the user-management endpoints below; the product permissions are used from spec 15. The user id always comes from the token (`sub`), never from a body or route.

## Identity (`/identity/api/auth`, anonymous, rate limited)

| Method and path | Body | Response |
| --- | --- | --- |
| `POST /register` | `{email, password, firstName, lastName}` | `200 {userId}`; `400` on invalid data. No role field: nobody self-registers as Admin. |
| `POST /login` | `{email, password}` | `200 {accessToken, expiresAt, user}` and sets the httpOnly refresh cookie; `401` for a bad login (one generic message) and for a locked account. |
| `POST /refresh` | none (cookie) | `200` same body as login, rotated cookie; `401` when the cookie is missing, expired, revoked or reused, or the account is locked or gone. |
| `POST /logout` | none (cookie) | `204`, cookie deleted, token family revoked. |

## Identity users (`/identity/api/users`, `users.manage`; the gateway route is `AdminOnly`)

Customer and Vendor tokens get `403`, no token `401`. Every change re-checks the acting admin in the database: a demoted admin with a still-valid token gets `403`, a locked or deleted one `401`, and nothing is written. A role change or a lock takes effect on the next login or refresh and ends the user's refresh sessions; an access token already issued works until it expires (`AccessTokenMinutes` plus 30 s).

| Method and path | Body | Response |
| --- | --- | --- |
| `GET /?search=&role=&page=1&pageSize=20` | none | `200 PagedResult<UserSummaryDto>` (`items`, `totalCount`, `pageNumber`, `pageSize`, ...), newest first; `pageSize` is capped at 50; `400` for an unknown `role` or `page`/`pageSize` below 1. `search` matches email and name, case-insensitive. |
| `GET /{id}` | none | `200 UserDto`, or `404`. |
| `PUT /{id}/roles` | `{roles: ["Vendor","Customer"]}` | `200 UserDto` with the new set (replaces the whole set); `400` for an empty list, duplicates or a role other than `Customer`, `Admin`, `Vendor`; `404`; `409` when you would remove your own `Admin` role or the last unlocked Admin's. |
| `POST /{id}/lock` | none | `200 UserDto` (`isLocked: true`); repeating it is a no-op. `404`; `409` when you lock yourself or the last unlocked Admin. |
| `POST /{id}/unlock` | none | `200 UserDto` (`isLocked: false`); repeating it is a no-op. `404`. |

`UserSummaryDto`: `id`, `email`, `displayName`, `roles[]`, `isLocked`, `createdAt`. `UserDto` adds `firstName` and `lastName`.

## Catalog (`/catalog/api`)

| Method and path | Policy | Notes |
| --- | --- | --- |
| `GET /products?search&categoryId&minPrice&maxPrice&pageNumber=1&pageSize=12&sortBy=newest` | anonymous | Paged. `sortBy` is `newest` (default), `name`, `priceAsc` or `priceDesc`; price sorts use the effective price (`salePrice ?? price`); `400` for any other value. Product has `id, name, description, price, currency, stockQuantity, categoryId, imageUrl?, salePrice?, imageUrls[], createdAt, ownerId?`. `imageUrls` lists every image, primary first. `ownerId` is a user id, so it is `null` unless the request carries a valid token whose roles grant `products.edit.any` (today only `Admin`); the read stays anonymous otherwise. |
| `GET /products/{id}` | anonymous | `404` if unknown. `ownerId` follows the same rule as the list. |
| `GET /products/mine?pageNumber=1&pageSize=12` | `products.create` (Vendor, Admin) | The caller's own products, newest first, page size capped at 50, `ownerId` always filled. `401` without a token, `403` for a Customer. Declared before `{id}`. |
| `POST /products` | `products.create` (Vendor, Admin) | `imageUrl` optional, absolute http(s); host must be in `ProductImages:AllowedOrigins` when that is set. `salePrice` optional, positive, below `price` and at most two decimal places. `additionalImageUrls` optional, at most 4, same URL rules. The owner is the token's `sub`; any `ownerId` in the body is ignored. `201`, `400` on validation, `403` for a Customer. |
| `PUT /products/{id}` | authenticated; the handler needs `products.edit.any`, or `products.edit.own` and ownership | Same rules as create; a full replace, so a missing `salePrice` clears the sale and `additionalImageUrls` is the whole set of extra images. The owner cannot be changed here. `200` with the product, `403` for a product that exists but is not the caller's (and for every unowned product unless the caller is an Admin), `404` unknown, `409` when the product changed between the check and the save (reload and retry). Publishes `ProductPriceChangedEvent` (with `salePrice`) when the price or the sale price changes. |
| `DELETE /products/{id}` | authenticated; the handler needs `products.delete.any`, or `products.delete.own` and ownership | `204`, `403`, `404`, `409` as for update. Publishes `ProductDeletedEvent`. |
| `PUT /products/{id}/owner` | AdminOnly | Body `{ownerId}` (a user id, or `null` to clear it; the product is then Admin-managed). Catalog does not check that the user exists or is a Vendor. `200` with the product, `404` unknown, `403` for a Vendor. |
| `GET /categories`, `GET /categories/{id}` | anonymous | |
| `POST /categories`, `PUT /categories/{id}`, `DELETE /categories/{id}` | AdminOnly (service and gateway) | A Vendor gets `403`. |

Gateway: product writes (`/catalog/api/products/**`, `POST`/`PUT`/`PATCH`/`DELETE`) use `VendorOrAdmin`; every other catalog write (categories) stays `AdminOnly`; reads stay anonymous. The service remains the source of truth for ownership.

## Basket (`/basket/api/basket`, Authenticated, always the caller's own)

| Method and path | Body | Response |
| --- | --- | --- |
| `GET /` | | `200 {userId, items[]}` or `404` when empty. |
| `PUT /items` | `{productId, quantity}` (absolute; `0` removes the line) | `200` basket. Name, price and stock come from Catalog. `400` above stock. |
| `DELETE /` | | `204` or `404`. |
| `POST /checkout` | `{shippingAddress, notes?}` | `200` and an order is started. `400` empty basket, out-of-stock or removed line. `409` the cart changed while the previous checkout is still unconfirmed. `503` Catalog down, or the broker did not accept the event within `BasketCheckout:PublishTimeoutSeconds` (retry the same checkout). |

## Order (`/order/api/orders`, Authenticated)

| Method and path | Body | Response |
| --- | --- | --- |
| `GET /mine` | | The caller's orders. |
| `GET /{id}` | | `200`, or `404` for someone else's order (an Admin may read any). |
| `DELETE /{id}` | `{reason}` | `204`, or `404` for someone else's order. Allowed until `Shipped` (`409` after); a paid order is cancelled without a refund. |
| `GET /?status=&page=&pageSize=` | | **Admin only** (`403` for a customer). Paged `OrderSummaryDto` (`id`, `userId`, `status`, `totalAmount`, `itemCount`, `createdAt`), newest first; `pageSize` is capped at 50; an unknown `status` is `400`. The `Paid` filter also lists legacy `Confirmed`. |
| `POST /{id}/ship` | | **Admin only.** `Paid` (or legacy `Confirmed`) to `Shipped`: `200` with the order, `404`, or `409` (any other status, including a repeat). |
| `POST /{id}/deliver` | | **Admin only.** `Shipped` to `Delivered`: `200`, `404`, or `409`. |

`OrderDto` also carries `cancellationReason` (set only when cancelled) and `updatedAt` (when the status last changed, null if never).

Statuses: `Pending`, `StockReserved`, `Paid`, `Confirmed` (legacy, treated as paid), `Shipped`, `Delivered`, `Cancelled`.

## Events (RabbitMQ, queue names `<service>-<event>`)

| Event | Published by | Consumed by |
| --- | --- | --- |
| `BasketCheckoutEvent` (has `CheckoutId`) | Basket | Order (creates one order per `CheckoutId`) |
| `OrderCreatedEvent` | Order | Catalog (reserves stock), Basket (confirms the user's in-flight checkout) |
| `StockReservedEvent` | Catalog | Order (`StockReserved`, then publishes `OrderConfirmedEvent`) |
| `StockReservationFailedEvent` | Catalog | Order (cancels) |
| `OrderConfirmedEvent` | Order | Payment (charges) |
| `PaymentProcessedEvent` | Payment | Order (`Paid` or cancel), Order's email consumer (a successful payment) |
| `OrderCancelledEvent` (with items) | Order | Catalog (releases stock), Basket (restores the cart), Order's email consumer |
| `OrderShippedEvent`, `OrderDeliveredEvent` (`OrderId`, `UserId`, `OccurredAt`) | Order (admin action) | Order's email consumers |
| `ProductPriceChangedEvent` (`OldPrice`, `NewPrice`, additive `SalePrice?`), `ProductDeletedEvent` | Catalog | Basket (drops the cached product; cart line price becomes `SalePrice ?? NewPrice`) |

## Identity internal (`/identity/api/internal`, role `Service` only)

| Method and path | Response |
| --- | --- |
| `GET /users/{id}/contact` | `{id, email, displayName}`, or `404`. Only a service token is accepted: customers and admins get `403`, no token `401`. Called by Order for order emails. |
