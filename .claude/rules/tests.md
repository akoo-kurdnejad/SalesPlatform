---
paths:
  - "tests/**"
---
# Test rules

Container registration test for new handlers: `application.md`.

## Database tests
- **Tests that need real database behaviour go in `Ordering.IntegrationTests`, never InMemory.** InMemory does not reproduce owned types, concurrency tokens, constraints or SQL types.
- A PostgreSQL test class derives from `PostgresTestBase` (constructor takes `PostgresFixture`). It gets an empty `Ordering` schema before each test, so assert on *all* rows; never filter by ids or payload.
- Use `Factory.Services.CreateScope()`: one scope = one DbContext = one "request".
- Don't add a second Postgres test project or collection: an xUnit collection fixture can't be shared across assemblies, so that would start a second container.
- Without Docker the fixture fails every test in the collection with an explicit "need Docker" message. This is intentional, never turn it into a Skip.
- Testcontainers tries several Docker endpoints (`DOCKER_HOST`, Docker Desktop pipe, …) and uses the first that works, so a wrong `DOCKER_HOST` alone does not reproduce "no Docker".
- Dev, tests and `deploy/docker-compose.yml` all use `postgres:17-alpine`; keep them on the same major version.

## Migration tests (data migrations)
- In `Ordering.IntegrationTests/MigrationTests`, **not** in a folder named `Migrations`: `.editorconfig` marks `**/Migrations/*.cs` as generated code, which turns off nullable analysis.
- Pattern (`ClosureReasonBackfillTests`): write the data through the real write path in the shared database, create a throwaway database in the same container, migrate it to the previous migration with `IMigrator`, copy the rows over with `COPY` (only the columns the old schema has), migrate to the new one and assert. Drop the database at the end. Also run the backfill again and Down/Up.

## Concurrency and failure tests
- `Task.WhenAll` alone does not prove a conflict path: one request may commit before the others start. Make it deterministic (example: `ConcurrentRequestsTests`):
  - hold the first commit with `BlockingCommitInterceptor`;
  - release it only when `LockWaits` sees the others waiting on a lock in `pg_stat_activity`.
- Inject interceptors and log capture through `OrderingApiFactory.WithTestHooks(...)`: same container and database, a new host. Simulate storage failures with `FailingSaveChangesInterceptor`.

## Mutation checks
- After breaking code temporarily to prove a test, restore the file by rewriting its content (`cat f.bak > f`), so its mtime is new. Run that command in Bash only, never in PowerShell: `>` in Windows PowerShell rewrites the file as UTF-16. `mv` from a backup keeps the old mtime, and MSBuild then keeps the broken DLL. Avoid `git restore`: it also discards uncommitted work in that file.

## Test host
- **WebApplicationFactory + Autofac:** with minimal hosting `ConfigureTestContainer` is never applied, and `IServiceCollection` overrides lose to Autofac modules. Override `CreateHost(IHostBuilder)` and call `builder.ConfigureContainer<ContainerBuilder>(...)` there.

## Architecture tests
- Every architecture rule has a self-test that applies it where the dependency *does* exist. A rule over types that were not loaded passes vacuously, so EF Core's and ASP.NET Core's HTTP assemblies are loaded explicitly. Keep this pattern when adding rules.
- `ServicesCoverageTests` (Framework.ArchitectureTests) fails until every new `src/Services/**/*.csproj` is referenced there and listed in `FrameworkArchitecture.ServiceAssemblies`.

## Framework tests
- One project per source project under `tests/Framework/`, named `<Project>.Tests`; test through public/protected APIs with small private test doubles.
