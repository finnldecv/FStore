# AI Workflow Rules

## Approach

Build FStore up to production in small steps, using a spec-driven workflow. The roadmap is `docs/project-plan.md`:
four phases, **one commit per phase**, and each phase must build and pass tests before the next starts.
The files in `context/` say what to build (`project-overview.md`), how it's structured (`architecture.md`), how to
write it (`code-standards.md`, `ui-context.md`) and where things stand (`progress-tracker.md`).
Always implement against these specs. Don't infer or invent behaviour from scratch.

## Scoping Rules

- Work on one feature unit at a time: one bullet of a phase in `docs/project-plan.md`, e.g. "Catalog reserves stock".
- Prefer small, verifiable steps over large speculative changes.
- Don't combine unrelated system boundaries in one step. Each service, the gateway, BuildingBlocks and the frontend are separate boundaries. A change to an event contract is the one exception: the contract and its consumers may change together.
- Don't start a later phase's work while the current phase is open, unless it's needed to unblock the current phase (note it in the tracker).

## When to Split Work

Split an implementation step if it combines:

- Backend service changes and frontend changes, e.g. the Basket API contract change and the `api/basket.ts` update, done as two units in that order.
- Several services' consumers or handlers, beyond one event contract and its direct consumers.
- An EF migration together with unrelated logic changes. Put the migration and its entity change in their own unit.
- Shared BuildingBlocks refactors (JWT, MassTransit, ValidationBehavior) mixed with behaviour changes.
- Behaviour not clearly defined in the context files.

If you can't verify a change end to end quickly (build, tests, plus one request or message flow), the scope is too broad, so split it.

## Handling Missing Requirements

- Don't invent product behaviour that the context files and `docs/project-plan.md` don't define.
- If a requirement is ambiguous, resolve it in the relevant context file before implementing.
- If a requirement is missing, add it as an open question in `progress-tracker.md` before continuing.
- Decisions already made (in `progress-tracker.md` → Architecture Decisions) aren't up for debate. Follow them.

## Protected Files

Don't change these unless explicitly told to:

- Applied EF migrations under `*/Infrastructure/Migrations/` (add new migrations instead), and `*ModelSnapshot.cs`, except when EF tooling regenerates it.
- `package-lock.json` and NuGet package versions, except when adding a package the plan requires. Never bump MassTransit past 8.x or MediatR past 11.x.
- `.env` and any real secret values. Edit `.env.example` and placeholders only.
- Published integration event contracts in `FStore.EventBus/Events/`: changes must be additive. A rename needs an explicit plan step (e.g. `OrderCancelEvent.cs` → `OrderCancelledEvent.cs` in Phase 1).
- Third-party library internals, `node_modules/`, `bin/`, `obj/`.
- `docs/project-plan.md`: update it only when the user changes the plan.

## Keeping Docs in Sync

Update the relevant context file whenever the implementation changes:

- System architecture or boundaries, saga events or order statuses → `architecture.md`
- Storage model decisions (new tables, Redis keys, cookies) → `architecture.md`
- Code conventions or standards → `code-standards.md`
- UI patterns, tokens or components → `ui-context.md`
- Feature scope or user flow → `project-overview.md`
- Progress, decisions and open questions → `progress-tracker.md` (always)
- User-visible setup or behaviour → `README.md`
- Deployment, env variables at launch, backups, manual steps → `deployment.md`
- Endpoints, auth policies, request and response shapes, events per flow → `api-reference.md`
- Deferred work and follow-ups → `backlog.md`

## Before Moving to the Next Unit

1. The current unit works end to end within its defined scope.
2. No invariant in `architecture.md` was broken.
3. `progress-tracker.md` reflects the finished work.
4. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
5. If the frontend was touched: in `src/Apps/FStore.Web`, `npm run lint`, `npm run test -- --run` and `npm run build` pass.
6. At the end of a phase: `docker compose up -d --build`, every container is healthy, the phase's verification steps in `docs/project-plan.md` pass, and then commit the phase (one commit per phase).
