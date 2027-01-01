# SalesPlatform

An e-commerce platform built as a long-term practice ground for **DDD, Clean Architecture, CQRS and microservices** on .NET 10.
Goal and roadmap: [docs/ROADMAP.md](docs/ROADMAP.md). Next step and known limitations: [docs/CHECKPOINT.md](docs/CHECKPOINT.md). Architecture decisions: [docs/adr/](docs/adr/README.md).

| Bounded context | Status |
|---|---|
| Ordering | In progress: domain model, EF Core persistence, Outbox/Inbox, `PlaceOrder` command |
| Catalog, Pricing, Basket, Inventory, Payment, Fulfillment, Notification, Customer, Identity | Planned |

## Prerequisites
- .NET SDK 10 or newer (see `global.json`)
- Docker Desktop (for PostgreSQL, and for the integration tests, which start their own `postgres:17-alpine` container)
- Repo-local tools (incl. `dotnet-ef`): run `dotnet tool restore` once after cloning

## Getting started
```powershell
# 1. Infrastructure
Copy-Item deploy/.env.example deploy/.env     # set POSTGRES_PASSWORD
docker compose -f deploy/docker-compose.yml up -d

# 2. Connection string (stored outside the repo)
dotnet user-secrets set "ConnectionStrings:OrderingDatabase" `
  "Host=localhost;Port=5433;Database=Ordering_DB;Username=postgres;Password=<your password>" `
  --project src/Services/Ordering/EndPoints/Ordering.WebApi

# 3. Build and test
dotnet build SalesPlatform.slnx
dotnet test  SalesPlatform.slnx      # Docker must be running: Ordering.IntegrationTests uses Testcontainers

# 4. Create or update the database schema (again after every new migration)
dotnet tool restore
dotnet ef database update `
  -p src/Services/Ordering/Infrastructure/Ordering.DataAccess `
  -s src/Services/Ordering/EndPoints/Ordering.WebApi

# 5. Run
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi
```
The API listens on `http://localhost:5278`. Health check: `/health`; OpenAPI (Development): `/openapi/v1.json`.
The app does not apply migrations on startup; without step 4, requests fail with a 500.

## Repository layout
```
src/Framework/                                  in-house building blocks shared by every service
  Framework.Domain                              Entity, AggregateRoot, ValueObject, Id, DomainEvent, business rules
  Framework.Application                         CQRS contracts, Autofac command bus, validation decorator, IUnitOfWork
src/Services/<Context>/
  ApplicationCore/<Context>.Domain              domain model
  ApplicationCore/<Context>.ApplicationService  commands, queries, validators
  Infrastructure/<Context>.DataAccess           EF Core, repositories, outbox
  EndPoints/<Context>.WebApi                    HTTP host
tests/Framework/                                framework tests
tests/Services/<Context>/                       tests per context
deploy/                                         docker-compose
```

## In-house framework
`src/Framework` holds the DDD + CQRS building blocks every service builds on. It used to be a separate repository
(github.com/akoo-kurdnejad/Framework); its full history was merged here with `git subtree`, and services now reference it
as projects, so a framework change and the service code that uses it are one change and one build.

| Project (package id) | Contents |
|---|---|
| `Framework.Domain` (`FrameworkDomainLibrary`) | `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `Id<T>`, `DomainEvent`, `IBusinessRule` / `BusinessRuleGuard` |
| `Framework.Application` (`FrameworkApplicationLibrary`) | `ICommand` / `ICommandHandler` / `ICommandBus`, `IQuery` / `IQueryHandler` / `IQueryBus`, `IDomainEventHandler`, Autofac command bus, validation decorator, `IUnitOfWork` |

Any FluentValidation `AbstractValidator<TCommand>` in an application assembly registered with the framework's Autofac module
runs automatically before the command handler:

```csharp
public sealed class PlaceOrderValidator : AbstractValidator<PlaceOrder>
{
    public PlaceOrderValidator() => RuleFor(c => c.Customer).NotEmpty();
}
```

The framework builds with stricter settings than service code (warnings are errors, `latest-recommended` analyzers); see
`src/Framework/Directory.Build.props`. It is still packable (`dotnet pack src/Framework/<Project>`) should a package ever be needed.

## Build configuration
- `Directory.Build.props` — shared project settings (target framework, nullable, analyzers); `src/Framework/Directory.Build.props` adds the framework's stricter rules.
- `Directory.Packages.props` — every NuGet version, in one place.
- `nuget.config` — nuget.org only.
- `.editorconfig` — formatting and naming conventions (`src/Framework/.editorconfig` adds framework analyzer tuning).
- `.github/workflows/ci.yml` — restore, build and test on every push and PR to `master`.

## Database migrations
```powershell
dotnet ef migrations add <Name> `
  -p src/Services/Ordering/Infrastructure/Ordering.DataAccess `
  -s src/Services/Ordering/EndPoints/Ordering.WebApi -o Migrations
```
