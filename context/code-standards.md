# Code Standards

## General

- Keep modules small and single-purpose. One use case per feature folder (`Features/<Aggregate>/{Commands,Queries}/<UseCase>/`).
- Fix root causes, and don't layer workarounds on top. A test or config hack that hides a broken flow counts as a bug.
- Don't mix concerns across layers. Api handles HTTP only. Application holds use cases, consumers and validation. Domain holds entities and rules. Infrastructure handles EF, Redis and external clients.
- Don't copy and paste shared plumbing (JWT setup, MassTransit setup, `ValidationBehavior`, exception handling): it belongs in `src/BuildingBlocks`.
- Keep MassTransit on 8.x and MediatR on 11.x (licensing).

## C# / .NET

- Nullable reference types are on. Don't use `!` to silence a nullable that can really be null. Validate it and fail fast instead.
- Use typed options (`IOptions<T>` + `.Validate(...)` + `.ValidateOnStart()`) for every config section. Read secrets only from configuration, never from literals.
- Throw domain-meaningful exceptions from `FStore.Common/Exceptions`:
  - `NotFoundException` (404);
  - `AppException` (400);
  - `UnauthorizedException` (401);
  - `ConflictException` (409);
  - FluentValidation `ValidationException` (400).
  Never throw a bare `Exception` for expected failures.
- Make state changes through domain methods (`order.MarkAsPaid()`, `product.ReserveStock(qty)`), not by setting properties from handlers. Keep fields private (no `public readonly List<>` backing fields, no public fields).
- Pass `CancellationToken` all the way through: handlers, EF calls and `PublishAsync`.
- Use async all the way. Don't call `.Result` or `.Wait()`.

## TypeScript (FStore.Web)

- Keep the existing TS strictness flags (`noUnusedLocals`, `noUnusedParameters`, `erasableSyntaxOnly`, `verbatimModuleSyntax`). Avoid `any`: use the interfaces in `src/api/*`.
- All HTTP goes through `src/api/client.ts` (`http`). Components never call axios directly.
- Server state goes through TanStack Query hooks in the feature folders (`features/*/hooks.ts`), with query keys namespaced per user (`['basket', userId]`).
- Keep auth state in `AuthContext`, with the access token in memory only. Never write tokens to `localStorage` or `sessionStorage`.
- Don't send server-owned fields: basket requests carry `{ productId, quantity }` only.

## React

- Use function components and hooks. Put feature code under `src/features/<feature>/` and shared layout under `src/shared/`.
- Wrap routes that need a session in `ProtectedRoute`, and admin routes in `AdminRoute`. These guards are for user experience only; the server always enforces access.
- Every page that loads data shows loading, error and empty states.
- Colocate tests with components as `*.test.tsx`, using `src/test/test-utils.tsx`.

## Styling

- Use Bootstrap 5 utilities and react-bootstrap components first. Add custom CSS only when Bootstrap can't express the layout.
- Custom colours use CSS custom properties from `ui-context.md`, never hard-coded hex values in components.
- Use FontAwesome icon classes (`fa-solid fa-*`), not inline SVGs.

## API Routes

- Controllers are thin: they map the request to a MediatR command or query and return the result. No business logic, no `DbContext` in controllers.
- Validate input with FluentValidation through `ValidationBehavior` before the handler runs.
- Enforce auth and ownership before any read of user data or any mutation:
  - put `[Authorize]` or a policy on every non-public endpoint;
  - get the user from `ICurrentUser`, never from route or body ids.
- Keep response shapes consistent:
  - DTOs for success;
  - RFC 7807 ProblemDetails for errors;
  - `201 Created` with a location header for creates;
  - `204` for updates and deletes.
- Give integration events past-tense names (`OrderCancelledEvent`), with the file name matching the type. Event contracts are additive only. Never remove or retype a field that's already published.
- Consumers must be idempotent:
  - tolerate redelivery, using the outbox/inbox or a unique key (`CheckoutId`, `OrderId`);
  - when the order is already in the target status, return without throwing.

## Data and Storage

- Relational data lives in each service's own SQL Server database. Carts live in Redis.
- Schema changes only through EF migrations, checked in under `<Service>.Infrastructure/Migrations`. Never edit a migration that's already applied.
- Use concurrency tokens (`rowversion`) on aggregates updated by concurrent consumers (Product stock).
- Store monetary values as `decimal`. Catalog uses the `Money` value object.
- Store only hashed refresh tokens, never raw ones.
- No secrets in `appsettings*.json`. Use placeholders there, `dotnet user-secrets` locally and `.env` for Compose.

## File Organization

- `src/Services/<Service>/FStore.<Service>.Api/`: `Program.cs`, controllers, Dockerfile, appsettings (no secrets).
- `src/Services/<Service>/FStore.<Service>.Application/`: `Features/`, `Consumers/`, `Behaviors/`, `DependencyInjection.cs` (registers MediatR, validators and consumers from **this** assembly).
- `src/Services/<Service>/FStore.<Service>.Domain/`: entities, value objects, enums, domain rules.
- `src/Services/<Service>/FStore.<Service>.Infrastructure/`: DbContext, EF configurations, migrations, repositories, external clients.
- `src/BuildingBlocks/FStore.Common/`: exceptions, middleware, auth, behaviours, shared models.
- `src/BuildingBlocks/FStore.EventBus/`: `Events/` contracts, `IEventBus`, MassTransit setup.
- `src/Apps/FStore.Web/src/`: `api/` (HTTP clients), `features/<feature>/` (pages, hooks, tests), `shared/` (layout, header, guards), `test/`.
- `tests/FStore.<Service>.{UnitTests,IntegrationTests}/`: mirror the source feature folders.
- `docs/`: plans and design docs. `context/`: these AI and spec context files.
