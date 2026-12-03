# SalesPlatform

An e-commerce platform built as a long-term practice ground for **DDD, Clean Architecture, CQRS and microservices** on .NET 10.
Project vision, bounded contexts and roadmap: [docs/CHECKPOINT.md](docs/CHECKPOINT.md).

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

# 3. Build, test, run
dotnet build SalesPlatform.slnx
dotnet test  SalesPlatform.slnx      # Docker must be running: Ordering.IntegrationTests uses Testcontainers
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi
```
The API listens on `http://localhost:5278`. Health check: `/health`; OpenAPI (Development): `/openapi/v1.json`.
In Development, EF Core migrations are applied on startup.

## Repository layout
```
src/Services/<Context>/
  ApplicationCore/<Context>.Domain              domain model
  ApplicationCore/<Context>.ApplicationService  commands, queries, validators
  Infrastructure/<Context>.DataAccess           EF Core, repositories, outbox
  EndPoints/<Context>.WebApi                    HTTP host
tests/Services/<Context>/                       tests per context
deploy/                                         docker-compose
nuget-local/                                    in-house Framework.* packages
```

## Build configuration
- `Directory.Build.props` — shared project settings (target framework, nullable, analyzers).
- `Directory.Packages.props` — every NuGet version, in one place.
- `nuget.config` — nuget.org plus `nuget-local/` for `FrameworkDomainLibrary` / `FrameworkApplicationLibrary`.
- `.editorconfig` — formatting and naming conventions.
- `.github/workflows/ci.yml` — restore, build and test on every push and PR to `master`.

## Database migrations
```powershell
dotnet ef migrations add <Name> `
  -p src/Services/Ordering/Infrastructure/Ordering.DataAccess `
  -s src/Services/Ordering/EndPoints/Ordering.WebApi -o Migrations
```
