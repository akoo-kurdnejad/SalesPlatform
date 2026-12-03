# CLAUDE.md — SalesPlatform

Long-term learning project: an e-commerce platform built with DDD, Clean Architecture, CQRS and microservices on .NET 10.
Vision, bounded contexts and the roadmap live in [docs/CHECKPOINT.md](docs/CHECKPOINT.md); the reasoning behind settled decisions is in [docs/adr/](docs/adr/README.md) — read both first and do not re-litigate settled design choices. A new architectural decision gets a new ADR (copy `docs/adr/0000-template.md`, written in Persian) before it is implemented; a changed decision supersedes the old ADR instead of editing it. If the core decision stands and only an implementation detail changes, append a dated `## Amendment N` section instead (rules in `docs/adr/README.md`; example: ADR-0011).

**Talk to the user in Persian.** Code, identifiers and commit messages are English. User-facing validation messages (FluentValidation) are Persian; `DomainException` messages are English.

## Current state
- Only the **Ordering** bounded context exists. Active phase: Application layer (`PlaceOrderCommand`) on top of Domain + EF Core persistence with Outbox/Inbox tables.
- No HTTP endpoints yet (`Controllers/` is empty), no message broker, no query side.

## Layout
```
src/Services/Ordering/
  ApplicationCore/Ordering.Domain               Aggregates, entities, value objects, domain events, state pattern. No EF/infra refs.
  ApplicationCore/Ordering.ApplicationService   Commands/handlers/validators, DTOs, IUnitOfWork, Autofac module.
  Infrastructure/Ordering.DataAccess            EF Core DbContext, configurations, repositories, outbox interceptor, migrations.
  EndPoints/Ordering.WebApi                     ASP.NET Core host, Autofac container, health checks, OpenAPI.
tests/Services/Ordering/                        xUnit:
  Ordering.Domain.Tests                         domain model, state per persisted status (no DB)
  Ordering.ApplicationService.Tests             validators (no DB)
  Ordering.DataAccess.Tests                     DI wiring, outbox interceptor, EF model rules (no DB, no InMemory)
  Ordering.WebApi.Tests                         real host + Autofac composition root (no DB)
  Ordering.ArchitectureTests                    layer dependencies (ArchUnitNET) + no DTOs in Domain's public surface
  Ordering.IntegrationTests                     everything that needs PostgreSQL: one Testcontainers container (postgres:17-alpine)
                                                per run, migrations once, Respawn reset before each test. Needs Docker.
deploy/                                         docker-compose for local infra.
nuget-local/                                    Vendored in-house Framework.* nupkgs (restore source, see nuget.config).
```
Dependency direction: WebApi → DataAccess → ApplicationService → Domain. Domain never references outer layers.

## In-house framework (NuGet, `nuget-local/`)
Do not re-implement these; build on them. **Source:** `D:\Framework\Framework` (separate git repo, github.com/akoo-kurdnejad/Framework; projects under `src/`, packed as version 1.0.0).
- **Framework.Domain** (`FrameworkDomainLibrary`): `Entity<TId>`, `AggregateRoot<TId>` (`RaiseDomainEvent`, `IAggregateRoot.DomainEvents/ClearDomainEvents`, `SequenceNumber` — **no `Version`**; `Order.Version` is defined in the Ordering domain), `ValueObject` (`GetEqualityComponents`), `Id<T>`, `IDomainEvent`/`DomainEvent` (`EventId`, `OccurredOnUtc`), `IBusinessRule`, `BusinessRuleGuard`, `BusinessRuleValidationException`, `DomainException`.
- **Framework.Application** (`FrameworkApplicationLibrary`): `ICommand`, `ICommand<T>`, `ICommandHandler<>`/`<,>` (`HandleAsync`), `ICommandBus`/`AutofacCommandBus` (`DispatchAsync`), `IQuery<T>`, `IQueryHandler<,>`, `IQueryBus` (`QueryAsync`), `IDomainEventHandler<T>`, `IDomainEventDispatcher`.
- To update them: pack the new version, drop the `.nupkg` in `nuget-local/`, bump the version in `Directory.Packages.props`.

## Conventions
- **Central package management**: versions only in `Directory.Packages.props`; `<PackageReference Include="X" />` without `Version` in csproj.
- Shared MSBuild defaults (TFM, nullable, analyzers) in `Directory.Build.props`. `Ordering.Domain` uses `<Nullable>annotations</Nullable>`.
- Aggregates: private ctor for EF + private ctor with invariants + static `Create(...)` factory. Strongly-typed ids (`OrderId : Id<Guid>`). Invariant failures throw `Ordering.Domain.Models.Orders.Exception.DomainException`.
- Order lifecycle uses the State pattern (`Models/Orders/States`); only `Status` is persisted. The state object is derived lazily inside `Order` (`State => _state ??= OrderState.From(Status)`, `_state` unmapped), so every load path works without help from the repository.
- Optimistic concurrency: `Order.Version` (`long`) is an EF concurrency token. `AggregateVersionInterceptor` bumps the root's `Version` whenever any entity of the aggregate changes (root, item, owned type), walking foreign keys up to the `IAggregateRoot`; new aggregates get `Version = 1`. Any new aggregate root gets the same treatment by having a `long Version` property configured with `IsConcurrencyToken()`.
- Application DTOs never enter the domain: handlers map DTO → value objects → `OrderItemInput`.
- Handlers are registered by assembly scan in `OrderingApplicationModule`; validation is a generic Autofac decorator (`ValidationCommandHandlerDecorator`).
- Domain events are written to `OutboxMessages` in the same transaction by `OutboxDomainEventInterceptor` (on `SaveChanges`).
- Time: inject `TimeProvider` (registered as `TimeProvider.System` in `Program.cs`), never `DateTime.Now/UtcNow` in domain/application code.
- Every new handler/service must resolve from the real container: `Ordering.WebApi.Tests/CompositionRootTests` boots the host without a DB — extend it when adding handlers.
- Tables in schema `Ordering`; money as `numeric(18,2)`; timestamps `timestamp with time zone`.

## Git workflow
- Every task runs on a new branch from an up-to-date `master`: `feature/phase<N>-t<M>-<slug>` (e.g. `feature/phase1-t1-state-concurrency`).
- **Do not commit, push or merge.** Leave all changes uncommitted on the branch; the owner reviews the diff and commits. At the end, summarise the changed files and suggest commit message(s).

## Commands
Git for Windows: `C:\Program Files\Git\cmd\git.exe` (on PATH; a shell/VS Code started before the install needs a restart to see it).

```powershell
dotnet build SalesPlatform.slnx
dotnet test  SalesPlatform.slnx      # needs Docker running (Ordering.IntegrationTests); ~15 s warm, first run pulls postgres:17-alpine
dotnet test  SalesPlatform.slnx --filter "FullyQualifiedName!~Ordering.IntegrationTests"   # fast loop without Docker
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi        # http://localhost:5278, /health, /openapi/v1.json

# Local Postgres: the user runs a `postgres` (17-alpine) container on 5433 with Ordering_DB, managed by their own
# compose file outside this repo (D:\docker\docker-compose-postgres.yml, together with pgAdmin on :8888).
# deploy/docker-compose.yml is for fresh machines only — it would collide on port 5433 here.
docker compose -f deploy/docker-compose.yml up -d

# EF Core migrations — dotnet-ef is a repo-local tool (dotnet-tools.json); run once per clone:
dotnet tool restore
dotnet ef migrations has-pending-model-changes -p src/Services/Ordering/Infrastructure/Ordering.DataAccess -s src/Services/Ordering/EndPoints/Ordering.WebApi
dotnet ef migrations add <Name> -p src/Services/Ordering/Infrastructure/Ordering.DataAccess -s src/Services/Ordering/EndPoints/Ordering.WebApi -o Migrations
dotnet ef database update      -p src/Services/Ordering/Infrastructure/Ordering.DataAccess -s src/Services/Ordering/EndPoints/Ordering.WebApi
```
- Connection string password is in **user-secrets** (`dotnet user-secrets list --project src/Services/Ordering/EndPoints/Ordering.WebApi`), not in appsettings. Never commit secrets.
- In Development, migrations run on startup (`DatabaseOptions:ApplyMigrationsOnStartup`).
- Always review generated migrations before applying (locks, data loss, nullability). Check the SQL with `dotnet ef migrations script <From> <To> ...`.
- `Ordering.Domain` uses nullable *annotations*: EF Core reads them, so changing `?` on a mapped property changes column nullability → check `has-pending-model-changes`.

## Gotchas learned the hard way
- **Owned types can't share an instance**: never assign the same `Address`/`Money` object to two owned navigations (EF throws on `Add`). `Order.Create` copies the shipping address for billing via `Address.Copy()`.
- Order lifecycle changes go through `_state` (`OrderState` subclasses); `Order.SetState` updates both `_state` and `Status`. New mutating behaviour = new virtual on `OrderState` + override in the states that allow it.
- Outbox rows use the domain event's `EventId` as `Id` and type `FullName` as `EventType` (consumers deduplicate on `Id`).
- **EF only checks the row it updates**: a change to an `OrderItem` or owned type alone leaves the `Order` row `Unchanged`, so without the version bump two concurrent item changes would not conflict. `SaveChangesInterceptor.SavingChanges` runs *before* EF's own `DetectChanges` — call `ChangeTracker.DetectChanges()` first when an interceptor inspects entity states.
- **Tests that need real database behaviour go in `Ordering.IntegrationTests`, never InMemory.** InMemory does not reproduce owned types, concurrency tokens, constraints or SQL types. A PostgreSQL test class derives from `PostgresTestBase` (constructor takes `PostgresFixture`). It gets an empty `Ordering` schema before each test, so assert on *all* rows; never filter by ids or payload. Use `Factory.Services.CreateScope()`: one scope = one DbContext = one "request".
  - Don't add a second Postgres test project or collection: an xUnit collection fixture can't be shared across assemblies, so that would start a second container.
- The PostgreSQL fixture fails every test in the collection with an explicit "need Docker" message when Docker is unreachable; this is intentional, never turn it into a Skip. Testcontainers tries several Docker endpoints (`DOCKER_HOST`, Docker Desktop pipe, …) and uses the first that works, so a wrong `DOCKER_HOST` alone does not reproduce "no Docker".
- Dev, tests and `deploy/docker-compose.yml` all use `postgres:17-alpine`; keep them on the same major version.
- Every architecture rule has a self-test that applies it where the dependency *does* exist. A rule over types that were not loaded passes vacuously; EF Core's assembly is loaded explicitly for that reason. Keep this pattern when adding rules.

## Open items
- No HTTP endpoint / command dispatch yet: `Controllers/` is empty and `ICommandBus` (`AutofacCommandBus`) is not registered. No exception→ProblemDetails mapping yet (`ValidationException`/`DomainException` would surface as 500).
- `OrderStatus` has StockReserved/AwaitingPayment/PaymentSuccess/PaymentFailed/StockFailed but no `OrderState` classes; such orders load fine, but any behaviour throws (`OrderState.From`). Add states before the saga writes these statuses.
- `DbUpdateConcurrencyException` is not mapped to HTTP 409 yet (phase 1 / T3).
- No outbox publisher (background worker) yet — rows accumulate in `Ordering.OutboxMessages`.
- The old DB password is in git history — rotate it in Postgres and update user-secrets.
