# Feature Spec 13: Roles and Permissions Foundation

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 8: User and role management, part 1 of 4 (`docs/project-plan.md`, item 1). Next: `14-user-management-api.md`, `15-vendor-product-ownership.md`, `16-admin-users-ui.md` |
| **Boundaries touched** | One unit per boundary: `FStore.Common` auth (U1), Identity role seeding and tokens (U2), docs and verification (U3). No EF migration expected, because roles are rows. U2 verifies this |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `02-security-update.md` |

---

## 1. Problem

1. **No seller role.** Only `Customer` and `Admin` exist (`UserRoles`, `AuthPolicies`). Every admin can do everything, and there is nothing in between.
2. **Policies check role names directly** (`AdminOnly`, `CustomerOrAdmin`), so "who may do what" is spread across controllers and the gateway.
3. **No own-versus-any distinction.** Nothing separates "edit any product" from "edit a product you created", which a vendor needs.

## 2. Goal

- A `Vendor` role, seeded with the other roles.
- A user can hold several roles, and the JWT carries all of them (one `role` claim each).
- A fixed role-to-permission map in code, checked through per-permission policies shared by every service and the gateway.

### Rules

- A **Vendor** may create products, and edit and delete **only the products they created**.
- A **Vendor** gets no admin features: no `users.manage`, no `orders.manage`.
- An **Admin** holds every permission. A **Customer** holds none.
- A Vendor also keeps the `Customer` role so they can buy (an admin assigns both, spec 14).

### Non-goals

- Per-user custom permission grants (backlog).
- Ownership checks on products (spec 15), user management endpoints (spec 14), UI (spec 16).
- Self-service vendor sign-up or approval (backlog). Only an admin assigns the role.

### Prerequisites

- Phases 1 to 7 are done. `AddFStoreJwtAuth` already registers policies for every service and the gateway (spec 02).

## 3. Target Design

| Permission | Admin | Vendor | Customer |
| --- | :-: | :-: | :-: |
| `products.create` | yes | yes | |
| `products.edit.own`, `products.delete.own` | yes | yes | |
| `products.edit.any`, `products.delete.any` | yes | | |
| `orders.manage` | yes | | |
| `users.manage` | yes | | |

```text
FStore.Common/Auth/
  AuthPolicies          + VendorRole, VendorOrAdmin, one policy name per permission
  Permissions           const strings (the table above)
  RolePermissions       static map: role -> permissions; a user's set is the union of their roles
  PermissionRequirement + handler   reads the `role` claims; nothing is stored in the token
Identity                UserRoles.Vendor, idempotent role seeding, one `role` claim per role in the token
```

## 4. Changes (units are in section 7)

### 4.1 FStore.Common

- Add `AuthPolicies.VendorRole`, `VendorOrAdmin`, and a `Permissions` class with the constants above.
- `RolePermissions` is the single source of truth. Roles not in the map grant nothing (deny by default). The `Service` role holds no user permissions.
- A `PermissionRequirement` and its handler succeed when any of the caller's `role` claims maps to the permission.
- `AddFStoreJwtAuth` registers `VendorOrAdmin` and one policy per permission, so the gateway and every service share them.
- Existing policies (`Authenticated`, `AdminOnly`, `CustomerOrAdmin`, `ServiceOnly`) keep their behaviour. `Vendor` is **not** added to `CustomerOrAdmin`.

### 4.2 Identity

- Add `UserRoles.Vendor`. Seed it idempotently next to `Customer` and `Admin` (running the seed twice creates no duplicate).
- The token service emits one `role` claim per role the user holds. Claims are still not remapped (`MapInboundClaims = false`).
- Registration still assigns `Customer` only. Nothing in this spec lets a user pick their own role.
- U2 confirms no EF migration is needed. If one turns out to be needed, it goes in its own unit.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Permissions are derived from roles at request time, not stored in the token | Tokens stay small, and a change to the map needs no new tokens |
| D2 | `.own` and `.any` are separate permissions | Spec 15 enforces ownership only when the caller has `.own` but not `.any` |
| D3 | `Vendor` is not in `CustomerOrAdmin` | A vendor gets no extra access by accident. A vendor who also shops holds both roles |
| D4 | Deny by default for unknown roles | A typo or a new role cannot grant access |

## 6. Open Questions

1. **Vendor also a customer.** Default: yes, the admin assigns `Vendor` and `Customer` together. *Needed before U2.* (Answered yes.)
2. **Vendor creates products.** Default: yes. *Needed before U1.* (Answered yes.)
3. **Where role names live.** `UserRoles` (Identity) and `AuthPolicies` (Common) both hold strings today. Default: keep both and add a test that they match, rather than make Identity reference Common constants. *Needed before U2.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | `FStore.Common`: constants, role-permission map, requirement and handler, policy registration, tests | Common tests pass. Vendor has `products.edit.own` and not `users.manage`. Admin has all. An unknown role has none |
| U2 | Identity: `Vendor` constant, seeding, multi-role tokens, tests | Identity tests pass. A user with two roles gets two `role` claims. Seeding twice creates no duplicate. No migration is needed (or the reason is recorded) |
| U3 | Docs (section 10) and verification (section 9) | The docs match the code |

## 8. Manual steps (you do these)

None. No secrets and no data changes.

## 9. Tests and Verification

**Unit / integration**
- **Common (U1):** the permission matrix in section 3, cell by cell; a multi-role user gets the union; an unknown role and the `Service` role get no user permissions; `CustomerOrAdmin` still rejects a Vendor-only caller.
- **Identity (U2):** seeding is idempotent; the access token carries every role; registration still assigns only `Customer`; the `UserRoles` and `AuthPolicies` strings match.

**End to end (U3)**
1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
2. Log in as the seeded admin and decode the token: it still carries `Admin`, and existing admin pages still work.
3. `git grep` finds no secrets in the tree.

## 10. Docs to update when done

- `context/architecture.md`: roles, the permission map and how policies derive from it.
- `context/api-reference.md`: roles and policies.
- `context/progress-tracker.md`: units to Completed, decisions D1 to D4, answers to the open questions.

## 11. Definition of Done

- [ ] Units U1 to U3 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
- [ ] A Vendor holds only create, edit-own and delete-own on products, and neither `users.manage` nor `orders.manage`.
- [ ] Existing Admin and Customer behaviour is unchanged.
- [ ] No NuGet or npm version changed, and `.env` is untouched. No secret is committed.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 3 are answered, and the answers are recorded in `progress-tracker.md`.
