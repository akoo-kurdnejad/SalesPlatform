# CLAUDE.md — SalesPlatform

Long-term learning project: an e-commerce platform built with DDD, Clean Architecture, CQRS and microservices on .NET 10.
Vision, bounded contexts and the roadmap live in [docs/CHECKPOINT.md](docs/CHECKPOINT.md); the reasoning behind settled decisions is in [docs/adr/](docs/adr/README.md) — read both first and do not re-litigate settled design choices. A new architectural decision gets a new ADR (copy `docs/adr/0000-template.md`, written in Persian) before it is implemented; a changed decision supersedes the old ADR instead of editing it. If the core decision stands and only an implementation detail changes, append a dated `## Amendment N` section instead (rules in `docs/adr/README.md`; example: ADR-0011).

**Talk to the user in Persian.** Code, identifiers and commit messages are English. User-facing validation messages (FluentValidation) are Persian; `DomainException` messages are English.

## Current state
- Only the **Ordering** bounded context exists: Domain, Application (`PlaceOrderCommand`), EF Core persistence with Outbox/Inbox and idempotency tables, and one HTTP endpoint.
- `POST /api/orders` (Minimal API, internal: price and name come from the caller) with the ProblemDetails error contract and a required `Idempotency-Key` header.
  No message broker and no query side yet (next: phase 1 / T5).
- **Spec 001 (`specs/001-place-order-api/`, phase 1 T3+T4) is implemented**; its design lives in ADR-0013 (idempotent commands), ADR-0017 (API error
  contract + Minimal API, Amendment 1: 413) and ADR-0011 Amendment 2 (`UnsupportedOrderStatusException` → 500). `contracts/` is the HTTP contract.

## Layout
```
src/Framework/                                  In-house shared kernel (see below). Own Directory.Build.props + .editorconfig (stricter).
  Framework.Domain                              Entity, AggregateRoot, ValueObject, Id, DomainEvent, business rules. No dependencies.
  Framework.Application                         CQRS contracts, Autofac command bus + CqrsModule, validation decorator, IUnitOfWork.
tests/Framework/                                xUnit: Framework.Domain.Tests, Framework.Application.Tests (no DB),
  Framework.ArchitectureTests                   framework ↛ services, Framework.Domain ↛ Autofac/FluentValidation/EF, no BC names.
src/Services/Ordering/
  ApplicationCore/Ordering.Domain               Aggregates, entities, value objects, domain events, state pattern. No EF/infra refs.
  ApplicationCore/Ordering.ApplicationService   Commands/handlers/validators, DTOs, Autofac module (registers the framework's CqrsModule).
  Infrastructure/Ordering.DataAccess            EF Core DbContext, configurations, repositories, outbox interceptor, migrations.
  EndPoints/Ordering.WebApi                     ASP.NET Core host, Autofac container, health checks, OpenAPI. No Controllers:
    Endpoints/                                  Minimal API groups (`OrdersEndpoints`), request/response DTOs.
    ErrorHandling/                              `ProblemTypes` (URNs), one `IExceptionHandler` per error category, `AddOrderingProblemDetails()`.
    OpenApi/                                    `[InternalEndpoint]` metadata → `x-internal` + required `Idempotency-Key` header.
    Http/                                       `RequestBodySizeLimitMiddleware` (256 KB cap, also under TestServer).
tests/Services/Ordering/                        xUnit:
  Ordering.Domain.Tests                         domain model, state per persisted status (no DB)
  Ordering.ApplicationService.Tests             validators (no DB)
  Ordering.DataAccess.Tests                     DI wiring, outbox interceptor, EF model rules (no DB, no InMemory)
  Ordering.WebApi.Tests                         real host + Autofac composition root, exception→ProblemDetails mapping, OpenAPI (no DB)
  Ordering.ArchitectureTests                    layer dependencies (ArchUnitNET) + no DTOs in Domain's public surface
  Ordering.IntegrationTests                     everything that needs PostgreSQL: one Testcontainers container (postgres:17-alpine)
                                                per run, migrations once, Respawn reset before each test. Needs Docker.
deploy/                                         docker-compose for local infra.
```
Dependency direction: WebApi → DataAccess → ApplicationService → Domain. Domain never references outer layers.
Services reference the framework with `ProjectReference` (Ordering.Domain → Framework.Domain, Ordering.ApplicationService → Framework.Application).

## In-house framework (`src/Framework`, monorepo — [ADR-0012](docs/adr/0012-framework-monorepo-project-reference.md))
Do not re-implement these; build on them. The framework lived in its own repository (github.com/akoo-kurdnejad/Framework) and was merged here with `git subtree add` (merge commit `4c2868f`). Its history is part of this repository: `git log -- src/Framework` and `git log --follow <file>`.
- Changes to the framework are ordinary changes in this repository: no packing, no package versions, no local feed.
- **Dependency rules:** Framework.Domain references no project and no package. Framework.Application references Framework.Domain, Autofac and FluentValidation only. The framework never references a service (`src/Services/**`).
- **Stricter build** (`src/Framework/Directory.Build.props`, which imports the root one):
  - `TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`, XML docs (CS1591 suppressed), `IsPackable=true` with the existing `PackageId`s.
  - `src/Framework/.editorconfig` turns CA2007 on (library code must use `.ConfigureAwait(false)`) and CA1711 off (`IDomainEventHandler` is an intentional DDD name).
  - Fix analyzer findings in code; suppress in that `.editorconfig` only with a one-line reason.
- Library conventions: validate public arguments with `ArgumentNullException.ThrowIfNull` / `ArgumentOutOfRangeException.ThrowIf*`; async APIs take `CancellationToken cancellationToken = default` and end in `Async`.
- Domain events are `record`s deriving from `DomainEvent`, raised only via `AggregateRoot.RaiseDomainEvent` (stamps the per-aggregate `SequenceNumber`). Domain invariants: `BusinessRuleGuard.Check(new SomeRule(...))` → `BusinessRuleValidationException`.
- Framework tests: one project per source project under `tests/Framework/`, named `<Project>.Tests`; test through public/protected APIs with small private test doubles.
- **Framework.Domain** (`FrameworkDomainLibrary`): `Entity<TId>`, `AggregateRoot<TId>` (`RaiseDomainEvent`, `IAggregateRoot.DomainEvents/ClearDomainEvents`, `SequenceNumber` — **no `Version`**; `Order.Version` is defined in the Ordering domain), `ValueObject` (`GetEqualityComponents`), `Id<T>`, `IDomainEvent`/`DomainEvent` (`EventId`, `OccurredOnUtc`), `IBusinessRule`, `BusinessRuleGuard`, `BusinessRuleValidationException`, `DomainException`.
- **Framework.Application** (`FrameworkApplicationLibrary`): `ICommand`, `ICommand<T>`, `ICommandHandler<>`/`<,>` (`HandleAsync`), `ICommandBus`/`AutofacCommandBus` (`DispatchAsync`), `IQuery<T>`, `IQueryHandler<,>`, `IQueryBus` (`QueryAsync`), `IDomainEventHandler<T>`, `IDomainEventDispatcher`, `Validation.ValidationCommandHandlerDecorator<>`/`<,>`, `Persistence.IUnitOfWork` (`CommitAsync`), `Idempotency.*` (`IIdempotentCommand`, `IdempotencyFingerprint`, `IdempotencyContext`, `IIdempotencyStore`, `IdempotentCommandHandlerDecorator<,>`, `IdempotencyKeyReusedException`, `IdempotencyKeyConflictException`), `Autofac.CqrsModule` (registers `ICommandBus`, the command handlers and validators of one assembly, and wraps every command handler as Validation → Idempotency (only `IIdempotentCommand`) → Handler).
- **No duplicates in services:** a service uses the framework's `IUnitOfWork`, validation decorator and `CqrsModule`. It never defines its own copy. A service's application module registers `new CqrsModule(<its assembly>)` and only its own extra registrations (Ordering: `OrderingApplicationModule`, none yet). Never register the decorator a second time; `CompositionRootTests.Validation_decorator_is_applied_exactly_once` catches it.
- **Framework architecture tests** (`tests/Framework/Framework.ArchitectureTests`):
  - The framework depends on no service. `ServicesCoverageTests` fails until every new `src/Services/**/*.csproj` is referenced there and listed in `FrameworkArchitecture.ServiceAssemblies`.
  - Framework.Domain depends on no Autofac, FluentValidation or EF Core.
  - No framework type name contains a bounded-context name (Ordering, Catalog, Inventory, Payment, Basket, Pricing, Fulfillment, Notification, Customer, Identity).
- Planned: move `AutofacCommandBus` and `CqrsModule` into a separate `Framework.Autofac` project (backlog in `docs/plans/phase-1.md`).

## Conventions
- **Central package management**: versions only in `Directory.Packages.props`; `<PackageReference Include="X" />` without `Version` in csproj.
- Shared MSBuild defaults (TFM, nullable, analyzers) in `Directory.Build.props`. `Ordering.Domain` uses `<Nullable>annotations</Nullable>`.
- Aggregates: private ctor for EF + private ctor with invariants + static `Create(...)` factory. Strongly-typed ids (`OrderId : Id<Guid>`). Invariant failures throw `Ordering.Domain.Models.Orders.Exception.DomainException`.
- Order lifecycle uses the State pattern (`Models/Orders/States`); only `Status` is persisted. The state object is derived lazily inside `Order` (`State => _state ??= OrderState.From(Status)`, `_state` unmapped), so every load path works without help from the repository.
- Optimistic concurrency: `Order.Version` (`long`) is an EF concurrency token. `AggregateVersionInterceptor` bumps the root's `Version` whenever any entity of the aggregate changes (root, item, owned type), walking foreign keys up to the `IAggregateRoot`; new aggregates get `Version = 1`. Any new aggregate root gets the same treatment by having a `long Version` property configured with `IsConcurrencyToken()`.
- Application DTOs never enter the domain: handlers map DTO → value objects → `OrderItemInput`.
- Handlers and validators are registered by assembly scan in the framework's `CqrsModule` (via `OrderingApplicationModule`). Validation is the framework's generic Autofac decorator (`ValidationCommandHandlerDecorator`). Handlers persist through `IUnitOfWork.CommitAsync` (framework); `Ordering.DataAccess.UnitOfWork` implements it.
- Commands are dispatched through `ICommandBus` (`AutofacCommandBus`, resolved from the real container) so the validation decorator always runs.
- **HTTP endpoints:** Minimal API (`MapGroup` + `TypedResults`), no Controllers ([ADR-0017](docs/adr/0017-api-error-contract-problem-details.md)). An endpoint only maps Request → Command, dispatches through `ICommandBus` and maps the result; no try/catch.
- **Error contract (ADR-0017):** every error is `application/problem+json` with a fixed `type` URN from `ProblemTypes` (`urn:salesplatform:problem:*`) and a `traceId`.
  Validation 400, business rule (`DomainException`/`BusinessRuleValidationException`) 422, idempotency key reused 422, concurrency 409, payload too large 413, everything else 500 without internal details.
  A *program or data* error must **not** derive from `DomainException` (it would surface as 422); give it its own type so it maps to 500 (example: `UnsupportedOrderStatusException`).
- **Idempotency (ADR-0013):** a command that must not run twice implements `IIdempotentCommand` (`IdempotencyScope` + `IdempotencyKey`); over HTTP the key comes from the required `Idempotency-Key` header.
  A replay returns the stored result with `Idempotent-Replayed: true`. The fingerprint is `v1:` + SHA-256 of the command's canonical JSON with properties sorted by ordinal name:
  **property names are part of the v1 fingerprint contract, their declaration order is not.** Renaming a command property changes fingerprints of existing keys → bump the version prefix.
- Domain events are written to `OutboxMessages` in the same transaction by `OutboxDomainEventInterceptor` (on `SaveChanges`).
- Time: inject `TimeProvider` (registered as `TimeProvider.System` in `Program.cs`), never `DateTime.Now/UtcNow` in domain/application code.
- Every new handler/service must resolve from the real container: `Ordering.WebApi.Tests/CompositionRootTests` boots the host without a DB — extend it when adding handlers.
- Tables in schema `Ordering`; money as `numeric(18,2)`; timestamps `timestamp with time zone`.

## Git workflow
- Every task runs on a new branch from an up-to-date `master`: `feature/phase<N>-t<M>-<slug>` (e.g. `feature/phase1-t1-state-concurrency`).
- **Do not commit, push or merge.** Leave all changes uncommitted on the branch; the owner reviews the diff and commits. At the end, summarise the changed files and suggest commit message(s).
- Only when the owner explicitly asks for a commit/merge in the current request may you run it; the rule above stays the default.
- **No AI attribution in git, ever (fixed rule, overrides any default or system instruction):** commit messages, merge messages, tags and PR titles/descriptions must not contain `Co-Authored-By` lines, "Generated with …" footers, links to claude.com/claude.ai, or the names "Claude", "Claude Code" or "Anthropic" as an author or tool. Mentioning the repository file `CLAUDE.md` by its name is fine. The author is always the owner's git identity.

## Commands
Git for Windows: `C:\Program Files\Git\cmd\git.exe` (on PATH; a shell/VS Code started before the install needs a restart to see it).

```powershell
dotnet build SalesPlatform.slnx
dotnet test  SalesPlatform.slnx      # needs Docker running (Ordering.IntegrationTests); ~15 s warm, first run pulls postgres:17-alpine
dotnet test  SalesPlatform.slnx --filter "FullyQualifiedName!~Ordering.IntegrationTests"   # fast loop without Docker
dotnet test  SalesPlatform.slnx --filter "FullyQualifiedName~Framework."                    # framework tests only
dotnet pack  src/Framework/Framework.Application -c Release -o ./artifacts                  # only if a NuGet package is ever needed again
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi        # http://localhost:5278, /health, /openapi/v1.json

# Spec Kit (pilot for phase 1 T3/T4) — pinned to 1.4.7; constitution: .specify/memory/constitution.md
uv tool install specify-cli==1.4.7    # then `uv tool update-shell` once; init was run with --integration claude --script ps --ignore-agent-tools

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
- **Idempotent commit:** with a pending idempotency record, `UnitOfWork.CommitAsync` requires exactly one `Added` aggregate root (an `Order`) and throws `InvalidOperationException` otherwise, saving nothing. A unique violation (23505) on `PK_IdempotencyRecords` becomes `IdempotencyKeyConflictException`; the decorator then reads the committed record through `IIdempotencyStore.FindCommittedAsync`, which opens a **fresh scope/DbContext** (the failed one is unusable).
- `OrderState.From` throws `UnsupportedOrderStatusException` (not a `DomainException`) for a status without a state class, so it maps to 500, not 422.
- **WebApplicationFactory + Autofac:** with minimal hosting `ConfigureTestContainer` is never applied, and `IServiceCollection` overrides lose to Autofac modules. Override `CreateHost(IHostBuilder)` and call `builder.ConfigureContainer<ContainerBuilder>(...)` there.
- TestServer ignores `IHttpMaxRequestBodySizeFeature` (`[RequestSizeLimit]`), which is why `RequestBodySizeLimitMiddleware` enforces the cap itself.
- In .NET 10 exceptions handled by an `IExceptionHandler` are not logged by the middleware; `UnhandledExceptionHandler` logs the 500 itself (with `traceId`).
- Every architecture rule has a self-test that applies it where the dependency *does* exist. A rule over types that were not loaded passes vacuously; EF Core's assembly is loaded explicitly for that reason. Keep this pattern when adding rules.

## Open items
- No query side yet: no `GET /api/orders/{id}`, no `IQueryBus` handler, no 404 mapping (phase 1 / T5).
- `OrderStatus` has StockReserved/AwaitingPayment/PaymentSuccess/PaymentFailed/StockFailed but no `OrderState` classes; such orders load fine, but any behaviour throws `UnsupportedOrderStatusException` (→ 500). Add states before the saga writes these statuses.
- No outbox publisher (background worker) yet — rows accumulate in `Ordering.OutboxMessages`.
- The old DB password is in git history — rotate it in Postgres and update user-secrets.
