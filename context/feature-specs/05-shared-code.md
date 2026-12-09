# Feature Spec 05: Shared Code (messaging setup, ValidationBehavior)

| | |
| --- | --- |
| **Status** | Draft. Confirm the open questions before implementing |
| **Phase** | Phase 3: Reliability and shared code, part 2 of 2 (`docs/project-plan.md`). Part 1 is `04-reliability.md` |
| **Boundaries touched** | `FStore.EventBus`, `FStore.Common`, and the Api/Application projects of Catalog, Basket, Order and Payment (Identity only if it uses the bus) |
| **Related context** | `context/architecture.md`, `context/code-standards.md`, `context/ai-workflow-rules.md`, `context/feature-specs/04-reliability.md` |

---

## 1. Problem

- **The MassTransit block is copy-pasted** in five services. Past bugs came from this: Basket and Payment registered consumers from the wrong assembly, so the consumers never ran. Retry, outbox and observability settings would have to be repeated five times.
- **`ValidationBehavior` is duplicated** in Catalog and Order, and Basket has none, so Basket commands skip FluentValidation.

## 2. Goal

- One `AddFStoreMessaging(...)` extension that every service calls, with the consumers assembly as a required argument so it cannot be wrong silently.
- One `ValidationBehavior<,>` in `FStore.Common`, registered in Basket too.
- No behaviour change for callers other than the retry defaults from spec 04 and Basket validation.

### Non-goals

- The outbox tables, `CheckoutId`, health checks and tracing themselves: `04-reliability.md` (this spec only gives them a place to plug in).
- A shared auth setup (already `AddFStoreJwtAuth`, Phase 2).
- Changing event contracts, or upgrading MassTransit/MediatR (stay on 8.x and 11.x).

### Prerequisites

- Phases 1 and 2 are done.
- `FStore.Common` must not depend on any service project.

## 3. Target Design

```csharp
// FStore.EventBus/MassTransitExtensions.cs
public static IServiceCollection AddFStoreMessaging(
    this IServiceCollection services,
    IConfiguration config,
    IHostEnvironment env,
    Assembly consumersAssembly,
    Action<IBusRegistrationConfigurator>? configureOutbox = null);
```

```csharp
// service Program.cs / DependencyInjection
services.AddFStoreMessaging(config, env,
    typeof(FStore.Order.Application.DependencyInjection).Assembly,
    x => x.AddEntityFrameworkOutbox<OrderDbContext>(o => { o.UseSqlServer(); o.UseBusOutbox(); }));
```

## 4. Changes

### 4.1 `AddFStoreMessaging` (`FStore.EventBus`)

- Reads the RabbitMQ options (typed, `.Validate(...).ValidateOnStart()`, from the existing `RabbitMq` settings) so a missing host or password fails at startup.
- `x.AddConsumers(consumersAssembly)`, the assembly is required. A startup check logs the number of consumers found, and **throws if a service that calls it with a consumers assembly finds none** (guards against the earlier wrong-assembly bug).
- RabbitMQ transport (host, credentials, virtual host), `ConfigureEndpoints` with a kebab-case endpoint name formatter, as the services use today.
- Default retry (exponential) and delayed redelivery as defined in spec 04, section 4.4. A hook lets a service override or skip it.
- `configureOutbox` runs on the registration configurator so each service adds its own `AddEntityFrameworkOutbox<TDbContext>` and `UseBusOutbox`. The receive-endpoint `UseEntityFrameworkOutbox` stays out of this spec (it is unit U2/U4/U5 in spec 04).
- Test environment: the `env` argument selects the InMemory transport (or skips the bus) so unit and integration tests need no broker. Match what each service does today.
- `IEventBus` registration stays as today.

### 4.2 Replace the five copy-pasted blocks

Catalog, Basket, Order and Payment (and Identity if it publishes) call `AddFStoreMessaging` and drop their own `AddMassTransit` blocks. The consumers assembly is the service's **Application** assembly (`typeof(<Service>.Application.DependencyInjection).Assembly`).

### 4.3 `ValidationBehavior<,>` (`FStore.Common`)

- Move the existing implementation to `FStore.Common` (MediatR 11 `IPipelineBehavior<,>`, runs all `IValidator<TRequest>` and throws a validation failure the `ExceptionMiddleware` maps to 400).
- Add a `services.AddValidationBehavior()` helper (or register the open generic in each service's `AddApplication`), and delete the Catalog and Order copies.
- Basket registers it too, and any Basket command with validators now returns 400 on bad input. Check the existing Basket handlers and tests for inputs that were silently accepted before.

## 5. Decisions in this spec

| # | Decision | Why |
| --- | --- | --- |
| D1 | Consumers assembly is a required parameter, and finding zero consumers throws | Makes the wrong-assembly bug impossible to repeat silently |
| D2 | Outbox is supplied by a callback, not built into the shared method | Basket has no SQL DbContext, and each service owns its own DbContext type |
| D3 | `ValidationBehavior` lives in `FStore.Common` | Shared plumbing belongs in BuildingBlocks (`CLAUDE.md`) |
| D4 | Retry defaults live in the shared method, with an override hook | One policy for the whole saga, changed in one place |

## 6. Open Questions

1. **Can `FStore.Common` reference FluentValidation and MediatR 11?** Check the current package references so BuildingBlocks does not gain a heavy dependency it should not have. If not, the behaviour goes in a new small package. *Needed before U2.*
2. **Identity and the bus.** Does Identity publish or consume anything today? If not, it does not call `AddFStoreMessaging`. *Needed before U1.*
3. **Test transport per service.** Confirm that every service's tests expect the bus to be skipped or in-memory in the Testing environment, so U1 does not break them. *Needed before U1.*

## 7. Implementation Units (in order, one at a time; see `ai-workflow-rules.md`)

| Unit | Scope | Verify |
| --- | --- | --- |
| U1 | `FStore.EventBus`: `AddFStoreMessaging` with options validation, required consumers assembly and the zero-consumer check. Unit tests for the extension | `dotnet build` and tests pass |
| U2 | Switch Catalog and Order to `AddFStoreMessaging`, remove their blocks | Build and tests pass, the saga harness test still passes |
| U3 | Switch Basket and Payment (the services that had the wrong assembly) | Consumers are registered and show in the startup log |
| U4 | `FStore.Common`: move `ValidationBehavior`, `AddValidationBehavior()`, delete the Catalog and Order copies | Build and tests pass |
| U5 | Register the behaviour in Basket, fix any tests that relied on unvalidated input | Basket tests pass, invalid input returns 400 |
| U6 | Verification (section 9) and docs sync (section 10). Commit | All scenarios pass |

If Identity uses the bus (Open Question 2) add it to U2 or U3. Spec 04 units that need the outbox start after U1.

## 8. Tests

**Unit**
- `AddFStoreMessaging`: throws on missing RabbitMQ options, throws when the consumers assembly has no consumers, registers the expected consumers for a known assembly.
- `ValidationBehavior`: passes through with no validators, throws with the failures when a validator fails, runs every validator.
- A consumer-registration test per service: every consumer type in the Application assembly is registered in the container.

**Integration**
- The existing saga harness test (checkout to `Paid`, and declined to `Cancelled`) passes unchanged on the shared setup.
- Basket: an invalid command returns 400.

## 9. Verification (end to end)

1. `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
2. `git grep AddMassTransit src/Services` shows no direct calls left outside the shared extension (and the outbox callbacks).
3. `git grep "class ValidationBehavior"` finds exactly one definition, in `FStore.Common`.
4. Start the stack: each service logs its registered consumers, and one checkout completes through the gateway as before.

## 10. Docs to update when done

- `context/architecture.md`: the shared messaging extension, its parameters, and the shared `ValidationBehavior`.
- `context/progress-tracker.md`: move these units to Completed, record D1–D4, close or carry over the Open Questions.
- `CLAUDE.md`: only if the "shared plumbing" line needs the new extension names.

## 11. Definition of Done

- [ ] Units U1–U6 complete, and every test in section 8 passes.
- [ ] `dotnet build FStore.slnx` and `dotnet test FStore.slnx` pass.
- [ ] Every scenario in section 9 passes.
- [ ] No service has its own copy of the MassTransit block or `ValidationBehavior`.
- [ ] No event contract changed and no NuGet version bumped.
- [ ] No invariant in `architecture.md` is broken.
- [ ] The docs in section 10 are updated.
- [ ] Open Questions 1–3 are answered, and the answers are recorded in `progress-tracker.md`.
