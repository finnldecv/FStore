# Feature Spec 14: User Management API

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 8: User and role management, part 2 of 4 (`docs/project-plan.md`, item 2 and the user-routes part of item 4). Follows `13-roles-permissions.md` |
| **Boundaries touched** | One unit per boundary: Identity application (U1), Identity API (U2), gateway (U3), docs and verification (U4). No EF migration expected, because lockout fields already exist on the Identity user. U1 verifies this |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `02-security-update.md`, `03-session-update.md`, `13-roles-permissions.md` |

---

## 1. Problem

1. **No way to manage users.** The only admin account is the seeded one, and roles can't be changed after registration.
2. **Roles would not take effect quickly.** Without revoking refresh tokens, a demoted or locked user could keep a session going.
3. **Easy to lock yourself out.** Without guard rails, an admin could remove their own Admin role or demote the last Admin.

## 2. Goal

- An admin can list and search users, set a user's roles, and lock or unlock an account.
- A role change or a lock takes effect within one access-token lifetime (`Jwt:AccessTokenMinutes` plus the validator's 30-second `ClockSkew`) and ends the user's refresh sessions.
- Guard rails keep at least one working Admin at all times.

### Non-goals

- Creating users from the admin panel, deleting users, password reset by an admin, email change (backlog).
- Self-service vendor sign-up or approval (backlog).
- Per-user custom permissions, and the UI (spec 16).

### Prerequisites

- Spec 13 is done: the `Vendor` role, the `users.manage` permission and its policy exist.

## 3. Target Design

```text
GET  /api/users                 ?search=&role=&page=&pageSize=   users.manage   -> PagedResult<UserSummaryDto>
GET  /api/users/{id}                                              users.manage   -> UserDto | 404
PUT  /api/users/{id}/roles      body { roles: ["Vendor","Customer"] }  users.manage   -> 200 UserDto | 400 | 404 | 409
POST /api/users/{id}/lock                                         users.manage   -> 200 | 404 | 409
POST /api/users/{id}/unlock                                       users.manage   -> 200 | 404

UserSummaryDto: id, email, displayName, roles[], isLocked, createdAt
Gateway:        /identity/api/users/**  -> AdminOnly
```

## 4. Changes (units are in section 7)

### 4.1 Identity application

- Add `GetUsersQuery(Search?, Role?, PageNumber, PageSize)`, `GetUserByIdQuery`, `SetUserRolesCommand(UserId, Roles)`, `LockUserCommand`, `UnlockUserCommand`, in `Features/Users/`.
- The list is ordered by `CreatedAt` descending with `Id` as the tie-breaker, and the page size is capped at 50. `Search` matches email and display name, case-insensitive. `Role` must be a known role.
- `SetUserRolesCommand` validation: the list is not empty, has no duplicates, and every item is a role in `UserRoles` (unknown gives 400). The command replaces the user's role set in one operation.
- Guard rails, each throwing `ConflictException` (409) with a clear message:
  - the caller can't remove their own `Admin` role;
  - the caller can't lock themselves;
  - the last unlocked Admin can't lose the role or be locked.
- **The last-Admin check and the change are one atomic step.** Two admins demoting or locking each other (or two different Admins) at the same moment must not leave zero unlocked Admins. Mechanism: the role change or lock runs in one serializable transaction that first takes an exclusive lock (`UPDLOCK, HOLDLOCK`) on the set of Admin role rows and unlocked Admin users it counts, counts the remaining unlocked Admins, and only then writes. A competing change waits, re-counts, and gets the 409. A conflict or deadlock the database reports is retried once, then answers 409. The count and the write are never in separate transactions.
- A missing user throws `NotFoundException`. Repeating a lock on a locked account (or an unlock on an unlocked one) is a safe no-op returning 200, because the end state is what the admin asked for.
- Lock uses the Identity lockout fields (`LockoutEnabled` plus an open-ended `LockoutEnd`), so no new column is needed. Login and refresh reject a locked user with `UnauthorizedException` (401).
- After a role change or a lock, revoke every active `RefreshToken` of that user in the same unit of work (the same transaction as the change), so the user can't mint new access tokens.
- **Login and refresh are serialized with these changes per user.** Role change, lock, **login** and refresh (spec 03) all take the same exclusive row lock on that user's `AspNetUsers` row (`UPDLOCK, HOLDLOCK`) at the start of their transaction. Under that lock, login and refresh re-read the user's lock state and roles, and login inserts its new refresh-token family in the same transaction (so the roles in the issued tokens and the stored family match what was read). A login or refresh therefore either commits before the change takes the lock (the change then revokes its tokens with the others), or waits until the change has committed, then sees the locked user or the new roles and answers 401 (locked) or issues tokens with the new roles. No login or refresh can commit a token family after a role change or lock has committed that reflects the old state. This keeps revocation inside the change's own transaction and adds no extra shared state.
- **The acting admin is re-checked against the database, not the token.** An access token can be up to `AccessTokenMinutes` stale, so a demoted or locked admin may still hold a token with the `Admin` role. Inside the same locked transaction, every command here (`PUT .../roles`, lock, unlock, including changes to the caller's own roles) first reads the acting user (`sub`) and requires that the account exists, is not locked, and currently holds `Admin`. If not, nothing is written and the answer is 403 (401 if the account is locked or gone). A stale token therefore cannot restore the caller's own `Admin` role or change anyone else's. The actor stays protected until commit: the transaction takes the `UPDLOCK, HOLDLOCK` lock on the actor's `AspNetUsers` row and on the actor's `Admin` row in `AspNetUserRoles` (the same locks as the last-Admin count) and holds them to commit. A concurrent demotion or lock of the actor needs the same locks, so it waits until this command has committed (the command then ran while the actor was a valid Admin), or runs first and this command is refused. This applies to unlock and lock as much as to role changes. To avoid deadlocks, locks are always taken in one fixed order: ascending user id (actor and target), then the Admin role rows. A deadlock the database reports is retried once, then answers 409, as above. The same check covers the last-Admin count. The 403 uses the handler-level 403 that spec 15 also needs; if `FStore.Common` has no such exception by then, adding a `ForbiddenException` mapped to 403 is its own small unit before U1.
- Every change logs the admin's `sub`, the target user id, and the old and new roles or lock state. Emails are not logged.

### 4.2 Identity API

- `UsersController` with `[Authorize(Policy = Permissions.UsersManage)]` on the class. The acting user id comes from `ICurrentUser`, never from the request body.
- Responses use `ProblemDetails` through the existing middleware. No exception detail leaks.

### 4.3 Gateway

- Add a `identity-users-route` for `/identity/api/users/{**catch-all}` with the `AdminOnly` policy, ahead of the anonymous identity route (the anonymous route stays for `/identity/api/auth/*`). Service-side checks remain the source of truth (spec 02).

### 4.4 Limits to document

- A removed role or a lock does not invalidate an access token already issued. It expires within `AccessTokenMinutes` plus the 30-second clock skew set in `AddFStoreJwtAuth` (kept as is). This is accepted and written in `architecture.md`.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | `PUT` replaces the whole role set | The admin sees and sets the final state, and there is no add/remove race |
| D2 | Guard-rail failures are 409, unknown roles are 400 | 409 means "valid request, but it conflicts with a rule"; 400 means "bad input" |
| D3 | Lock and unlock are idempotent | A double-click or a second admin gets the same end state, with no error |
| D4 | Lockout fields are reused, no new column | Identity already checks them, and no migration is needed |
| D5 | Refresh tokens are revoked on every role change and lock | The change ends refresh sessions, and the user falls out within one access-token lifetime |

## 6. Open Questions

1. **Short-lived access tokens.** Accepting up to `AccessTokenMinutes` of delay after a change is the default. Do you want a deny-list for immediate effect? That adds shared state and is not worth it for now. *Needed before U1.*
2. **Last-Admin rule.** Count only unlocked Admins (default), or all Admins? *Needed before U1.*
3. **Page size and search.** Default 20 per page, capped at 50, search on email and display name. *Needed before U1.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | Identity application: queries, commands, validators, guard rails, token revocation, locked-user rejection, tests | Identity tests pass (section 9). No migration is needed (or the reason is recorded, and any migration goes in its own unit) |
| U2 | Identity API: `UsersController`, policy, tests | Identity tests pass. Vendor and Customer get 403, no token gets 401, Admin gets 200 |
| U3 | Gateway: `identity-users-route` with `AdminOnly`, tests | Gateway tests pass. A non-admin is rejected at the gateway for `/identity/api/users` |
| U4 | Docs (section 10) and the end-to-end run (section 9) | The docs match the code, every scenario passes |

## 8. Manual steps (you do these)

None required. Before using this on a real deployment, make sure at least two admins exist, so a mistake never leaves the site without one.

## 9. Tests and Verification

**Unit / integration**
- **Application (U1):**
  - concurrency (real SQL Server): two simultaneous demotions or locks of the only two unlocked Admins leave exactly one unlocked Admin, and the loser gets 409; a refresh or a login racing a role change or a lock either commits before it (and its tokens are revoked by it) or, after it, is refused with 401 (locked) or issues tokens with the new roles. No refresh token issued from the old state is active for that user once the change has committed;
  - list filters by role and search, pages, orders stably, and caps the page size;
  - set-roles validates (empty, duplicate and unknown roles give 400) and replaces the set;
  - an admin removing their own `Admin` role, locking themselves, or demoting or locking the last unlocked Admin gives `ConflictException`;
  - a missing user gives `NotFoundException`;
  - concurrency (real SQL Server): an unlock by admin A racing the demotion (and, in a second case, the lock) of A by admin B ends in one of two consistent states only: the unlock commits first and the demotion or lock then applies, or the demotion or lock commits first and the unlock is refused (403, or 401 if A was locked) with the target still locked. A is never both demoted and the author of a committed unlock that ran after the demotion;
  - a demoted admin (or a locked one) holding a still-valid token cannot change roles, lock or unlock, including re-granting their own `Admin` role: 403 (401 if locked), and nothing is written;
  - lock and unlock are idempotent;
  - a role change and a lock revoke the user's refresh tokens;
  - a locked user can't log in or refresh (401).
- **API (U2):** Customer and Vendor tokens get 403 on every endpoint; no token gets 401; Admin gets 200, 400, 404 and 409 as above.
- **Gateway (U3):** `/identity/api/users` rejects a non-admin; `/identity/api/auth/*` stays anonymous.

**End to end (U4)**
1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
2. `docker compose up -d --build`: as admin, list users and give a test user the `Vendor` and `Customer` roles. After their next login the token carries both.
3. Lock that user: their refresh now fails with 401, and their access token stops working within `AccessTokenMinutes`. Unlock restores login.
4. Try to remove your own `Admin` role, and to lock yourself: both give 409.
5. As that Vendor, call `GET /identity/api/users` through the gateway: 403.
6. `git grep` finds no secrets in the tree.

## 10. Docs to update when done

- `context/architecture.md`: the users API, role and lock flow, the access-token delay limit.
- `context/api-reference.md`: the five endpoints, roles, responses and DTOs.
- `context/progress-tracker.md`: units to Completed, decisions D1 to D5, answers to the open questions.

## 11. Definition of Done

- [ ] Units U1 to U4 complete, and every test in section 9 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
- [ ] Only an admin can list users, set roles and lock or unlock. Everyone else gets 401 or 403.
- [ ] The guard rails return 409, never 500, and an Admin always remains.
- [ ] A role change or a lock revokes the user's refresh tokens.
- [ ] EF migrations (if any) are in their own units, and no applied migration was edited.
- [ ] No NuGet or npm version changed, and `.env` is untouched. No secret is committed.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1 to 3 are answered, and the answers are recorded in `progress-tracker.md`.
