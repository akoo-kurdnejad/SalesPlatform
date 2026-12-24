---
paths:
  - "src/Services/*/ApplicationCore/*.ApplicationService/**"
  - "src/Framework/Framework.Application/**"
---
# Application rules

Why: [ADR-0006](../../docs/adr/0006-cqrs-command-query-handlers.md), [ADR-0007](../../docs/adr/0007-dtos-never-enter-domain.md), [ADR-0013](../../docs/adr/0013-idempotent-commands.md). Saving the idempotency record: `ef-core.md`.

## Building blocks (Framework.Application, `FrameworkApplicationLibrary`)
- Commands: `ICommand`, `ICommand<T>`, `ICommandHandler<>`/`<,>` (`HandleAsync`), `ICommandBus`/`AutofacCommandBus` (`DispatchAsync`).
- Queries: `IQuery<T>`, `IQueryHandler<,>`, `IQueryBus` (`QueryAsync`). Events: `IDomainEventHandler<T>`, `IDomainEventDispatcher`.
- `Persistence.IUnitOfWork` (`CommitAsync`), `Validation.ValidationCommandHandlerDecorator<>`/`<,>`, `Validation.ValidationQueryHandlerDecorator<,>`.
- `Autofac.AutofacQueryBus` implements `IQueryBus`.
- `Idempotency.*`: `IIdempotentCommand`, `IdempotencyFingerprint`, `IdempotencyContext`, `IIdempotencyStore`, `IdempotentCommandHandlerDecorator<,>`, `IdempotencyKeyReusedException`, `IdempotencyKeyConflictException`.
- `Autofac.CqrsModule` registers `ICommandBus` and the command handlers and validators of one assembly, and wraps every command handler as Validation → Idempotency (only `IIdempotentCommand`) → Handler.
  It also registers `IQueryBus` and wraps every query handler as Validation → Handler, but scans **no** query handlers.

## Handlers and registration
- **No duplicates in services:** a service builds on the framework's `IUnitOfWork`, validation decorator and `CqrsModule` and never defines its own copy.
- Handlers and validators are registered by assembly scan. A service's application module registers `new CqrsModule(<its assembly>)` and only its own extra registrations (Ordering: `OrderingApplicationModule`, none yet).
- Never register a decorator a second time; `CompositionRootTests.Validation_decorator_is_applied_exactly_once` (and its idempotency twin) catches it.
- Every new handler/service must resolve from the real container: `Ordering.WebApi.Tests/CompositionRootTests` boots the host without a DB — extend it when adding handlers.
- Dispatch commands through `ICommandBus` and queries through `IQueryBus` (both resolved from the real container) so the validation decorator always runs.
- **Queries (ADR-0006):** the query, its validator and its result DTO live here (`Features/<Aggregate>/Queries`, `DTOs/`); the query **handler** lives in the data-access layer (Ordering: `Ordering.DataAccess/Queries`), reads the `DbContext` directly and is registered by that layer's module. It never uses the aggregate or its repository (`QueryHandlerDependencyTests`).
- An error that is not a business rule (not found, version mismatch) is its own exception in `Exceptions/`, deriving from `Exception`, not `DomainException`; each maps to its own status in the API.
- Handlers persist through `IUnitOfWork.CommitAsync`.
- Application DTOs never enter the domain: handlers map DTO → value objects → `OrderItemInput`.
- Time: inject `TimeProvider` (registered as `TimeProvider.System` in `Program.cs`), never `DateTime.Now/UtcNow` in domain/application code.
- ApplicationService does not depend on EF Core or `Microsoft.AspNetCore.Http` (`LayerDependencyTests`).

## Validators
- Size limits are public constants on the validator (`MaxItems`, `MaxQuantity`), and messages are built from them.
- Per-line rules (`RuleForEach`, duplicate check) run only while the list is within its limit, so an oversized request gets one error and no unbounded work.
- Anchor a regex with `\z`, not `$`: in .NET `$` also matches before a trailing newline.

## Idempotent commands (ADR-0013)
- A command that must not run twice implements `IIdempotentCommand` (`IdempotencyScope` + `IdempotencyKey`).
- It must create exactly one aggregate and return its `Guid`, one per lifetime scope. State-changing commands (confirm, cancel) are not covered; extending it needs an ADR.
- Validation runs before idempotency, so an invalid request never consumes a key.
- The fingerprint is `v1:` + SHA-256 of the command's canonical JSON with properties sorted by ordinal name: **property names are part of the v1 contract, their declaration order is not.**
- Renaming, adding or removing a property changes the fingerprints of existing keys → bump the version prefix. This includes nested DTOs (`PlaceOrderItemDTO`, `PlaceOrderAddressDTO`).
