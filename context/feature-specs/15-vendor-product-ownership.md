# Feature Spec 15: Vendor Product Ownership

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 8: User and role management, part 3 of 4 (`docs/project-plan.md`, item 3 and the catalog-route part of item 4). Follows `13-roles-permissions.md`. Independent of `14-user-management-api.md` |
| **Boundaries touched** | One unit per boundary: Catalog EF migration (U1, own unit), Catalog domain and application (U2), Catalog API (U3), gateway (U4), docs and verification (U5) |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `01-saga-update.md`, `02-security-update.md`, `13-roles-permissions.md` |

---

## 1. Problem

1. **Products have no owner.** Any admin can edit any product, and there is no way for a seller to manage only their own.
2. **A vendor role is useless without ownership.** Spec 13 gives a Vendor `products.edit.own` and `products.delete.own`, but nothing yet decides what "own" means.
3. **Existing products have no creator.** Products made before this spec need a clear rule.

## 2. Goal

- A Vendor can create products, and edit and delete **only the products they created**.
- An Admin can manage every product and can assign or change a product's owner.
- A Vendor can list their own products.

### Non-goals

- Vendor access to other vendors' products, categories, orders or sales (Vendors get no `orders.manage`).
- Categories: they stay Admin-only to write. A Vendor picks from existing categories.
- Vendor sign-up, approval, shops or storefront pages per vendor (backlog).
- Stock or price rules per vendor, and the UI (spec 16).

### Prerequisites

- Spec 13 is done: `products.create`, `products.edit.own/any`, `products.delete.own/any` and their policies exist.

## 3. Target Design

```text
Product.OwnerId        nullable user id (the creator's `sub`); null = unowned, Admin-managed

POST   /api/products               products.create                 sets OwnerId from the token
PUT    /api/products/{id}          .edit.any, or .edit.own + owner  -> 200 | 403 | 404
DELETE /api/products/{id}          .delete.any, or .delete.own + owner -> 204 | 403 | 404
GET    /api/products/mine          products.create                 -> the caller's products (paged)
PUT    /api/products/{id}/owner    AdminOnly   body { ownerId|null } -> 200 | 404
GET    /api/products, /{id}        anonymous (unchanged)

Gateway: catalog write route -> VendorOrAdmin; read route stays anonymous
```

## 4. Changes (units are in section 7)

### 4.1 Migration (own unit)

- Add a nullable `OwnerId` column to `Products` with an index. Existing products stay `null` (unowned). No data is changed, and an applied migration is never edited.

### 4.2 Domain and application

- `Product.OwnerId` is set once on create from the token's `sub`. A client-supplied owner is ignored on create and update.
- Authorization helper (one place, used by update and delete): the caller may act when they hold the `.any` permission, or hold the `.own` permission and `product.OwnerId == caller id`. An unowned product is Admin-only. The check runs in the handler, using `ICurrentUser`, so it can't be skipped by a controller mistake. The ownership read alone is not the guard: update and delete must load the product as a **tracked entity** and write it through `SaveChanges`, so `Product.RowVersion` (the existing concurrency token) is enforced. If an admin reassigns or clears the owner (or another write changes the product) between the check and the save, the save raises `DbUpdateConcurrencyException`; the handler maps it to `ConflictException` (409, the existing mapping in `FStore.Common`), makes no retry and no partial change, and the caller re-reads. Bulk or untracked writes (`ExecuteUpdate`, `ExecuteDelete`) are not used for these paths.
- A product that exists but is not the caller's gives **403**. A missing product gives 404. (Product ids are public through the storefront, so 403 reveals nothing.)
- `GetMyProductsQuery(PageNumber, PageSize)`: the caller's products, newest first, page size capped at 50.
- `AssignProductOwnerCommand(ProductId, OwnerId?)` (Admin only): sets or clears the owner. The id is stored as given, because Catalog doesn't read Identity data (see Q1 for validation).
- Stock reservation, release and price events are untouched, and event contracts do not change.
- Every edit, delete and owner change logs the caller's `sub`, the product id and the old and new owner.

### 4.3 Catalog API

- `ProductsController`: create uses `products.create`. Update and delete require authentication, and the handler performs the own-or-any check (a policy cannot know the owner). The new routes are `GET /api/products/mine` (policy `products.create`, so anonymous callers get 401 and Customers 403) and `PUT /api/products/{id}/owner` (`AdminOnly`). Anonymous access is limited to the existing public reads, `GET /api/products` and `GET /api/products/{id}`. The literal segment `mine` is declared before `{id}`.
- **`ownerId` in `ProductDto`:** the owner id is a user id, so it is not public. `ProductDto.OwnerId` is filled (a) on `GET /api/products/mine` (always the caller's own id), and (b) on the public `GET /api/products` and `GET /api/products/{id}` only when the request carries a valid token whose `role` claims grant `products.edit.any` (today only `Admin`; tokens carry roles, never permission claims, spec 13 D1). The check is the shared permission policy `products.edit.any` evaluated on the request's user (`IAuthorizationService`, derived from the `role` claims), not a claim named after the permission; these two reads authenticate optionally and stay anonymous otherwise. For every other caller, including anonymous ones, the field is `null`. This is what spec 16 U4 relies on (the Admin owner column, a Vendor's per-row buttons from `mine`). Tests: anonymous and Customer responses have no owner id, an Admin's list and detail (a token with `role` = `Admin`) do, a Vendor's token on the public list and detail does not, and `mine` does.

### 4.4 Gateway

- `VendorOrAdmin` applies only to the **product** write paths (`/catalog/api/products/**`: create, update, delete, owner). **Category write paths stay `AdminOnly`** at the gateway, and a Vendor is rejected there. How the routes are split (separate route entries, ordering) is a design choice for U4. The service stays the source of truth, so a Customer is rejected at both places.
- In the Catalog service, `CategoriesController` Create, Update and Delete (`POST`, `PUT`, `DELETE`) require the Admin role (`AdminOnly`). Today they have no attribute and rely on the gateway alone, so this is added in U3 (D6 and defence in depth, spec 02 D3). Category reads stay anonymous.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Ownership is checked in the handler | A policy can't see the product. One helper keeps the rule in one place |
| D2 | A non-owner gets 403, not 404 | Products are public, so there is nothing to hide, and 403 is clearer for the UI |
| D3 | Unowned products are Admin-only | Existing data stays safe, and an Admin can hand a product to a vendor later |
| D4 | Admin can assign or clear the owner | Lets an admin move catalog items to a new vendor without recreating them |
| D5 | The owner id comes only from the token on create | A vendor can't create products in someone else's name |
| D6 | Categories are Admin-only to write | Keeps the shared taxonomy clean and avoids vendor-by-vendor duplicates |

## 6. Open Questions

1. **Owner validation.** Catalog can't check that an `ownerId` is a real user with the `Vendor` role. Default: accept any non-empty id string from an Admin, and let the admin UI choose only from users with the `Vendor` role. Alternative: a service-to-service lookup to Identity (uses `ServiceOnly`). *Needed before U2.*
2. **Deleting a product with stock reservations.** Default: keep the current delete behaviour. Check in U2 whether an in-flight order needs a guard, and record the answer. *Needed before U2.*
3. **When a vendor is demoted.** Default: their products stay owned by them, and they can no longer edit them (they lack `.own`). An admin can reassign. *Needed before U2.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Catalog EF migration: nullable `OwnerId` plus index (**own unit**) | Migration applies on a clean and an existing database. Existing rows have `OwnerId = null` |
| U2 | Catalog domain and application: `OwnerId`, own-or-any helper, create sets owner, update and delete checks, `mine` query, assign-owner command, tests | Catalog tests pass (section 9) |
| U3 | Catalog API: policies, `mine` and `owner` routes, tests | Catalog tests pass. Statuses match the matrix in section 9 |
| U4 | Gateway: `catalog-write-route` becomes `VendorOrAdmin`, tests | Gateway tests pass. A Customer is rejected at the gateway, a Vendor passes |
| U5 | Docs (section 10) and the end-to-end run (section 9) | The docs match the code, every scenario passes |

## 8. Manual steps (you do these)

1. **Confirm the open questions** (section 6) before U2.
2. **Back up the Catalog database** before the migration reaches a non-disposable environment (`deployment.md`).
3. **Assign owners** to any existing products that should belong to a vendor, through the owner endpoint (or the admin UI from spec 16).

## 9. Tests and Verification

**Unit / integration**
- **Application (U2):** create sets `OwnerId` from the token and ignores any supplied owner; the own-or-any helper returns true for Admin, true for a Vendor on their own product, and false for a Vendor on another's or an unowned product, and for a Customer; `mine` returns only the caller's products and pages; assign-owner sets and clears; an update or delete whose product changed owner after the check (a real SQL Server test: the owner is reassigned between the load and the save) gives 409 and changes nothing.
- **API matrix (U3):**

| Caller | Own product | Other vendor's product | Unowned product |
| --- | :-: | :-: | :-: |
| Admin: update, delete | 200 / 204 | 200 / 204 | 200 / 204 |
| Vendor: update, delete | 200 / 204 | 403 | 403 |
| Customer: update, delete | 403 | 403 | 403 |
| No token | 401 | 401 | 401 |

  Also: a Vendor can create (201) and the owner equals their `sub`; a Customer can't create (403); a Vendor can't call the owner route (403); `GET /api/products` stays anonymous; `GET /api/products/mine` gives 401 without a token and 403 for a Customer; a Vendor and a Customer get 403 on category create, update and delete (in the service, and at the gateway for the Vendor).
- **Migration (U1):** existing rows survive with `OwnerId = null`.
- **Saga (existing harness):** checkout, stock reservation and release scenarios still pass.

**End to end (U5)**
1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
2. `docker compose up -d --build`. Register a test user (it gets `Customer`) and give it `Vendor` **without spec 14**, directly in the Identity database (roles are seeded by spec 13):
   `INSERT INTO AspNetUserRoles (UserId, RoleId) SELECT u.Id, r.Id FROM AspNetUsers u CROSS JOIN AspNetRoles r WHERE u.Email = '<test email>' AND r.Name = 'Vendor' AND NOT EXISTS (SELECT 1 FROM AspNetUserRoles x WHERE x.UserId = u.Id AND x.RoleId = r.Id);`
   Log in again so the token carries both roles. (Once spec 14 is done, an admin can use its API instead.)
3. As that vendor, create **two** products (both appear in `mine`), edit one, and delete that one. Keep the other for step 5. Edit a seeded product: 403.
4. As admin, assign a seeded product to the vendor. The vendor can now edit it. Clear the owner: the vendor gets 403 again.
5. As a customer, check out the vendor's remaining product from step 3 (still owned by the vendor) and reach `Paid`.
6. Call a write endpoint as a customer through the gateway: 403.
7. `git grep` finds no secrets in the tree.

## 10. Docs to update when done

- `context/architecture.md`: product ownership, the own-or-any rule, unowned products.
- `context/api-reference.md`: the changed and new Catalog endpoints, roles and responses.
- `context/deployment.md`: the migration and backup note.
- `context/progress-tracker.md`: units to Completed, decisions D1 to D6, answers to the open questions.

## 11. Definition of Done

- [ ] Units U1 to U5 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
- [ ] A Vendor can create products, and can edit and delete only the ones they created. Everyone else gets 401 or 403 as in the matrix.
- [ ] An Admin can manage every product and assign or clear the owner.
- [ ] A client can't set the owner on create or update.
- [ ] Event contracts are unchanged, the EF migration is in its own unit, and no applied migration was edited.
- [ ] No NuGet or npm version changed, and `.env` is untouched. No secret is committed.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 3 are answered, and the answers are recorded in `progress-tracker.md`.
