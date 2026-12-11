# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

FStore is an event-driven e-commerce platform: .NET 10 microservices (Catalog, Basket, Order, Payment, Identity) behind a YARP gateway, a React 19 + Vite frontend, RabbitMQ (MassTransit) for messaging. See `README.md` for the checkout saga walkthrough.

## Commands

```bash
cp .env.example .env              # fill in every variable (SQL_SA_PASSWORD, JWT_SECRET_KEY base64 >= 32 bytes, RABBITMQ_*, ADMIN_*)
docker compose up -d --build      # full stack: web :5173, gateway :5000, RabbitMQ UI :15672

dotnet build FStore.slnx
dotnet test FStore.slnx           # integration tests use Testcontainers, so Docker must be running
dotnet test tests/FStore.Catalog.UnitTests/FStore.Catalog.UnitTests.csproj --filter "FullyQualifiedName~ClassName.MethodName"

cd src/Apps/FStore.Web
npm run dev | build | lint | test   # `npm test` runs vitest; single file: npx vitest run path/to/file.test.tsx
```

CI (`.github/workflows/ci.yml`) builds and tests `FStore.slnx` once in Release, then runs the frontend lint, tests and build. Pushes to `master` also publish the images to GHCR; `docker-compose.prod.yml` runs them.

## Architecture

- `src/Services/<Name>/FStore.<Name>.{Api,Application,Domain,Infrastructure}`: Clean Architecture per service. Api = HTTP only; Application = MediatR (CQRS) use cases in `Features/<Aggregate>/{Commands,Queries}/<UseCase>/`, plus MassTransit consumers and FluentValidation; Domain = entities with state-changing methods (`order.MarkAsPaid()`, `product.ReserveStock(qty)`); Infrastructure = EF Core/Redis. Each service owns its datastore (Basket uses Redis, others SQL Server).
- `src/BuildingBlocks/FStore.Common`: shared exceptions (`NotFoundException`→404, `AppException`→400, `UnauthorizedException`→401, `ConflictException`→409), middleware, result models. Shared plumbing (JWT, MassTransit, ValidationBehavior) belongs here, not copy-pasted per service.
- `src/BuildingBlocks/FStore.EventBus`: integration event contracts (`Events/`) and the `IEventBus` abstraction over MassTransit. Changes to published events must be additive.
- `src/Gateways/FStore.ApiGateway`: YARP routes from the `ReverseProxy` config section; validates JWTs and defines policies (`Authenticated`, `AdminOnly`, `CustomerOrAdmin`). Claims are not remapped (`MapInboundClaims = false`; name claim `name`, role claim `role`). Every service registers JWT validation through `AddFStoreJwtAuth` (`FStore.Common`) from one `Jwt:{Issuer,Audience,SigningKeyBase64,AccessTokenMinutes}` section (issuer/audience `FStore.Identity` / `FStore.Client`). The signing key is never committed: it comes from `.env` (Compose, `JWT_SECRET_KEY`) or `dotnet user-secrets`, and a service refuses to start without a valid one.
- Saga is choreography-based (no orchestrator): Basket → Order → Catalog (stock reservation) → Order → Payment → Order, with `OrderCancelledEvent` triggering compensation in Catalog and Basket. All consumers must stay idempotent.
- `src/Apps/FStore.Web`: React frontend. All HTTP goes through `src/api/client.ts`; server state via TanStack Query hooks in `features/*/hooks.ts` (query keys namespaced per user); access token kept in memory only (never localStorage/sessionStorage); route guards `ProtectedRoute` / `VendorRoute` / `AdminRoute`.
- Tests live in `tests/` as `FStore.<Service>.{UnitTests,IntegrationTests}`.

## Project workflow rules

The repo uses a spec-driven workflow; read `context/ai-workflow-rules.md`, `context/code-standards.md` and `context/architecture.md` before substantial work, and follow `docs/project-plan.md` (phased, one feature unit at a time). Key constraints:

- Keep **MassTransit on 8.x and MediatR on 11.x** (licensing). Don't bump NuGet versions or edit `package-lock.json` unless a plan step requires it.
- Don't edit applied EF migrations (add new ones) or `.env`; edit `.env.example` for placeholders.
- Don't mix boundaries in one change (a service, the gateway, BuildingBlocks and the frontend are separate units; EF migrations go in their own unit).
- Use typed options with `.Validate(...).ValidateOnStart()` for config; throw the `FStore.Common` exceptions for expected failures; pass `CancellationToken` through; no `!` to silence real nullables.
- Update the matching `context/*.md` file (always `progress-tracker.md`) when implementation changes; `docs/project-plan.md` changes only when the user changes the plan.
