# Feature Spec 16: Admin Users UI and Vendor Views

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 8: User and role management, part 4 of 4 (`docs/project-plan.md`, items 5 to 7). Follows `14-user-management-api.md` and `15-vendor-product-ownership.md` |
| **Boundaries touched** | Frontend only, one unit per concern (U1 to U4), then docs and verification (U5). No backend, gateway or migration change |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `context/ui-context.md`, `08-ui-polish.md`, `13-roles-permissions.md`, `14-user-management-api.md`, `15-vendor-product-ownership.md` |

---

## 1. Problem

1. **No admin page for users.** The endpoints from spec 14 exist, but an admin can only use them with a raw API call.
2. **No vendor experience.** A Vendor can call the product endpoints from spec 15, but the admin product pages show every product and don't know about roles.
3. **The header and routes ignore the new role.** `AdminRoute` is the only role guard, and there is no way for a Vendor to reach product management without being an Admin.

## 2. Goal

- An admin can search and filter users, edit their roles, and lock or unlock them, from `/admin/users`.
- An admin can assign or clear a product's owner from the product admin page.
- A Vendor can reach the product pages, sees only their own products, and gets edit and delete buttons only on those.
- The header and routes show only what the signed-in user may use.

### Non-goals

- Vendor sign-up, approval or "become a vendor" requests (added to `backlog.md`).
- Creating or deleting users, password reset by an admin.
- Vendor access to orders, users or sales pages.
- New colours or components outside the spec 08 tokens.
- Any backend, gateway or migration change.

### Prerequisites

- Specs 13, 14 and 15 are done and running. Roles come from the in-memory access token (never from localStorage, per `CLAUDE.md`).

## 3. Target Design

```text
/admin/users               AdminRoute    table: search, role filter, paging; row actions: edit roles, lock/unlock
/admin/products            VendorRoute   Admin: all products; Vendor: GET /api/products/mine
/admin/products/new, /:id  VendorRoute   create / edit (buttons shown only when the user may change the product)
/admin/orders              AdminRoute    unchanged

Guards     ProtectedRoute (signed in) / VendorRoute (Vendor or Admin) / AdminRoute (Admin)
Header     Admin: Products, Orders, Users   Vendor: Products   Customer: neither
Hooks      features/admin/users/hooks.ts   features/admin/hooks.ts (products by role)
```

## 4. Changes (units are in section 7)

### 4.1 API client and hooks (U1)

- `api/users.ts`: list, get, set roles, lock, unlock, through `src/api/client.ts` only.
- Hooks in `features/admin/users/hooks.ts`: `useUsers(filters)`, `useUser(id)`, `useSetUserRoles`, `useLockUser`, `useUnlockUser`. Query keys are namespaced per user, as elsewhere. Mutations invalidate the users list and the affected user.
- `api/products.ts` gains `getMyProducts` and `assignProductOwner`. The product list hook picks `mine` for a Vendor and the full list for an Admin.
- A 4xx from a guard rail (409, 400) shows the server's message. Buttons are disabled while a mutation runs.

### 4.2 Users page (U2)

- `features/admin/users/AdminUsersPage`: a table (name, email, roles as badges, status badge, created), a search box, a role filter, paging, and a spec 08 empty state.
- A role editor (modal): checkboxes for `Customer`, `Admin`, `Vendor`, saved with one `PUT`. Save is disabled until something changes, and at least one role is required.
- Lock and unlock with a confirmation. On the signed-in admin's own row, **lock is disabled** with a short tooltip, and the role editor **stays available** for permitted changes: the `Admin` checkbox is checked and disabled (with a tooltip), while `Customer` and `Vendor` can still be added or removed. The server also enforces both rules (spec 14).
- Loading, error and 403 states are handled. A white panel on the warm background, per spec 08, and no hard-coded colours.

### 4.3 Route guards and header (U3)

- Add `VendorRoute` (Vendor or Admin) next to `AdminRoute` and `ProtectedRoute`. A signed-out user goes to login, and a signed-in user without the role goes to a 403-style page (or home with a message, matching the existing guards).
- Routes: `/admin/users` and `/admin/orders` stay under `AdminRoute`. `/admin/products*` moves to `VendorRoute`.
- The header reads roles from the auth context (decoded from the in-memory token) and shows Products for Vendor or Admin, and Orders and Users for Admin only.
- A Vendor who also has `Customer` keeps cart, checkout and orders.

### 4.4 Vendor product views (U4)

- `ownerId` comes from the rules in spec 15 §4.3: `mine` always includes it, and the full list and detail include it only for an Admin's token. A Vendor's own-row check uses `mine`; an anonymous or Customer response has none.
- The product admin list calls `mine` for a Vendor, and shows an owner column for an Admin (owner id or "Unowned"; resolved to a name from the users list if cheap, otherwise the id).
- Edit and delete buttons show when the user is an Admin, or a Vendor on a product whose `ownerId` equals their id. A 403 from the server still shows its message.
- Admin only: an "Assign owner" control on the product page, with a picker of users that have the `Vendor` role (from `useUsers` filtered by role) and a "Clear owner" option.
- The product form is unchanged for fields. The create form doesn't send an owner (the server sets it).

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | The UI hides what the user can't do, and the server still enforces it | Hiding is for usability. Spec 13 to 15 are the real access control |
| D2 | Roles are read from the in-memory token | Matches the rule that nothing sensitive goes in localStorage |
| D3 | On the admin's own row, lock and the `Admin` checkbox are disabled; other roles stay editable | Prevents the common mistakes early without blocking harmless changes, and the server's 409 still backs it |
| D4 | Owner picker lists only `Vendor` users | Catalog doesn't validate owner ids (spec 15, Q1), so the UI is the guard |
| D5 | One role editor with a single `PUT` | Matches the replace-the-set API (spec 14, D1) |

## 6. Open Questions

1. **Owner column.** Show the raw owner id, or look up the vendor's name? Default: look up from the already loaded users list for Admins, and fall back to the id. *Needed before U4.*
2. **No-access page.** Redirect to home with a message (default), or a dedicated 403 page? A 404/403 page is also in Phase 7 item 4. *Needed before U3.*
3. **Role changes for the signed-in user.** Spec 14 revokes the user's refresh tokens on every role change, so a silent refresh cannot pick up new roles. Default: after an admin saves a change to their own roles, the UI signs them out and sends them to login (with a short message) so the new token carries the new roles. The same applies if a change made elsewhere makes the silent refresh fail with 401: the existing sign-out path runs. *Needed before U3.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | API client and hooks for users, `mine` and assign-owner, tests | Frontend lint, test and build pass. Hooks invalidate the right queries |
| U2 | Users page: table, search, filter, paging, role editor, lock/unlock, tests | Frontend lint, test and build pass. Own-row lock and `Admin` checkbox are disabled, other roles are editable, and server errors show |
| U3 | `VendorRoute`, route changes, role-based header, tests | Frontend lint, test and build pass. A Vendor can't open `/admin/users` or `/admin/orders` |
| U4 | Vendor product views: `mine` list, owner column, per-row buttons, assign-owner control, tests | Frontend lint, test and build pass. A Vendor sees only their own products |
| U5 | Docs (section 10) and the end-to-end run (section 9) | The docs match the code, every scenario passes |

## 8. Manual steps (you do these)

1. **Confirm the open questions** (section 6) before U3.
2. **Check the pages** at 360, 768 and 1440 px in a real browser, as the earlier UI specs deferred.

## 9. Tests and Verification

**Frontend (Vitest)**
- **Users page:** the list renders, search and role filter send the right query, paging works; the role editor saves the chosen set and requires at least one role; lock and unlock ask for confirmation; a 409 shows the server message; the signed-in admin's own row has lock disabled and the `Admin` checkbox disabled, while `Customer` and `Vendor` stay editable; saving a change to their own roles signs them out and redirects to login, and a failed refresh (401) after a role change does the same.
- **Guards:** a signed-out user goes to login; a Customer is blocked from `/admin/*`; a Vendor reaches `/admin/products` and is blocked from `/admin/users` and `/admin/orders`; an Admin reaches all.
- **Header:** Customer sees no admin links, Vendor sees Products only, Admin sees Products, Orders and Users.
- **Vendor products:** a Vendor's list uses `mine`; buttons show only on their own products; an Admin sees every product and the owner control; the owner picker lists only Vendors.

**End to end (U5)**
1. In `src/Apps/FStore.Web`: `npm run lint && npm run test -- --run && npm run build` pass. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` still pass.
2. `docker compose up -d --build`: as admin, open `/admin/users`, search a user and give them `Vendor` and `Customer`.
3. Sign in as that user: the header shows Products (no Orders or Users). `/admin/users` is blocked.
4. As the vendor, create a product, then edit and delete it. A seeded product is not listed under `mine`.
5. As admin, assign a seeded product to the vendor: it now appears in the vendor's list.
6. As admin, lock the vendor: their refresh token is revoked at once, but the access token already issued keeps working until it expires (up to `AccessTokenMinutes`, spec 14). The vendor is signed out on the first request after that expiry, when the client's refresh fails with 401. (There is no activity-independent trigger: an idle page stays signed in visually until its next request.)
7. On your own row, the `Admin` checkbox and Lock are disabled. Change your own `Vendor` role: you are signed out, and after logging in again the token reflects the change.
8. The colour grep from spec 08 finds no hard-coded hex, and `git grep` finds no secrets in the tree.

## 10. Docs to update when done

- `context/ui-context.md`: the users page, role editor, guards, role-based header, vendor product views.
- `context/architecture.md`: the three route guards and where roles come from.
- `context/api-reference.md`: only if the endpoint docs from specs 14 and 15 need corrections.
- `context/backlog.md`: add vendor sign-up and approval, per-user permissions, and creating or deleting users from the admin panel.
- `context/progress-tracker.md`: units to Completed, decisions D1 to D5, answers to the open questions.

## 11. Definition of Done

- [ ] Units U1 to U5 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx`, `dotnet test FStore.slnx`, and the frontend lint, test and build pass.
- [ ] An admin can search users, edit roles, lock and unlock, and assign or clear a product owner.
- [ ] A Vendor reaches only the product pages, sees only their own products, and gets edit and delete only on those.
- [ ] The header and routes match each role, and the server still enforces every rule.
- [ ] No new colours or hard-coded hex, and no token or role data in localStorage or sessionStorage.
- [ ] No backend, gateway or migration change, no NuGet or npm version change, and `.env` and `package-lock.json` untouched.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 3 are answered, and the answers are recorded in `progress-tracker.md`.
