---
paths:
  - "src/Services/*/Infrastructure/**"
---
# EF Core and persistence rules

Why: [ADR-0008](../../docs/adr/0008-postgresql-efcore-database-per-service.md), [ADR-0009](../../docs/adr/0009-transactional-outbox-inbox.md), [ADR-0013](../../docs/adr/0013-idempotent-commands.md). Migration commands and review rules: CLAUDE.md, Commands. Owned types: `domain.md`.

## Mapping
- Tables in schema `Ordering`; money as `numeric(18,2)`; timestamps `timestamp with time zone`.
- A foreign key to a strongly-typed key uses the same CLR type (`OrderId`, with its converter), not `Guid`: EF rejects the mismatch. The column stays `uuid`.

## Read rows for queries (ADR-0006)
- Query handlers read flat, `internal` read rows (`Queries/OrderReadRow`, `OrderItemReadRow`) mapped onto the **existing** tables with `ToView`, never the aggregate. `ToView` keeps them out of migrations; no database view exists.
- Their configurations live apart, in `Queries/Configuration/`, and write out every column's name and type; they must equal the write model's configuration.
- **A column change touches both models in the same change:** the write configuration and the read row with its configuration. `ReadRowModelTests` (DataAccess.Tests) compares them, and `has-pending-model-changes` must stay empty: a change there means a read row is mapped wrong.
- Read with `AsNoTracking()` and `Select` straight into the DTO, in one SQL command where the result must be consistent (details and its ETag).
- **`Ordering.DataAccess` depends on `Ordering.ApplicationService` on purpose; keep it:** query handlers take its queries and return its DTOs. A self-test in `LayerDependencyTests` expects this dependency.

## Data migrations (backfill)
- A backfill the model cannot express is hand-written SQL in the generated migration (`migrationBuilder.Sql`), kept as a `public const` on the migration class so a test can run it again. Example: `AddOrderClosureReason.BackfillSql`.
- It must be safe to run twice (write only empty columns) and must not touch `Version`: raw SQL bypasses `AggregateVersionInterceptor`, and moving existing data is no change to the order.
- It runs in the migration's transaction, after any `ALTER TABLE`, so the table stays locked until it ends: keep it a single set-based statement and say so in the review.
- Test it on real data shapes: `Ordering.IntegrationTests/MigrationTests` (see `tests.md`).

## Optimistic concurrency
- `Order.Version` (`long`) is an EF concurrency token. Any new aggregate root gets the same treatment by having a `long Version` property configured with `IsConcurrencyToken()`.
- `AggregateVersionInterceptor` bumps the root's `Version` whenever any entity of the aggregate changes (root, item, owned type), walking foreign keys up to the `IAggregateRoot`; new aggregates get `Version = 1`.
- **EF only checks the row it updates:** a change to an `OrderItem` or owned type alone leaves the `Order` row `Unchanged`, so without the bump two concurrent item changes would not conflict.
- **A foreign key without a navigation from the parent is a reference, not part of the aggregate** (`IdempotencyRecord` → `Orders`): it does not bump `Version`. A real child entity therefore needs a navigation on its parent.
- `SaveChangesInterceptor.SavingChanges` runs *before* EF's own `DetectChanges`: call `ChangeTracker.DetectChanges()` first when an interceptor inspects entity states.

## Outbox
- Domain events are written to `OutboxMessages` in the same transaction by `OutboxDomainEventInterceptor` (on `SaveChanges`).
- Outbox rows use the domain event's `EventId` as `Id` and type `FullName` as `EventType` (consumers deduplicate on `Id`).

## Unit of work and idempotency
- `Ordering.DataAccess.UnitOfWork` implements the framework's `IUnitOfWork`.
- The idempotency record is saved in the same `SaveChanges` as the aggregate and its outbox rows, never in a separate one.
- With a pending record, `CommitAsync` requires exactly one `Added` aggregate root (an `Order`) and throws `InvalidOperationException` otherwise, saving nothing.
- A unique violation (23505) on `PK_IdempotencyRecords` becomes `IdempotencyKeyConflictException`. It is recognised by constraint name, so `IdempotencyRecordConfiguration.PrimaryKeyName` must not change.
- The decorator then reads the committed record through `IIdempotencyStore.FindCommittedAsync`, which opens a **fresh scope/DbContext** (the failed one is unusable).
