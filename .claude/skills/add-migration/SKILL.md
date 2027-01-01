---
name: add-migration
description: Create and review one EF Core migration for the Ordering service. Use when the EF model has changed and a migration must be added, or when asked to "add a migration". Not for applying migrations to a database.
argument-hint: "<MigrationName>"
---

# Add an EF Core migration

Migration name: `$ARGUMENTS` (PascalCase, says what changes, e.g. `AddOrderCancelReason`). If it is empty, propose one from the model change and continue.

Run everything from the repository root. `<ef-paths>` below is the `-p ... -s ...` pair from CLAUDE.md, Commands.

**Never change the local database here:** no `database update`. The owner applies the migration after reviewing it; undoing the file does not undo its effect on the database. Apply only when the owner explicitly asks in the current request.

## 1. Prepare
1. Read `.claude/rules/ef-core.md`; for owned types or nullability also `.claude/rules/domain.md`.
2. If `dotnet ef --version` fails, run `dotnet tool restore`.
3. Run `git status`. If an uncommitted migration already exists, stop and ask whether to extend or replace it.

## 2. Is there a change?
Run `dotnet ef migrations has-pending-model-changes <ef-paths>` and read its exit code directly (not through a pipe):
- **0:** the model matches the snapshot. Stop, say so, create nothing.
- **Not 0:** either there are changes, or the build failed. Read the message; fix a build failure first.

## 3. Create
1. Note the current last migration as `<Previous>`: `dotnet ef migrations list --no-connect <ef-paths>`.
2. `dotnet ef migrations add <Name> -o Migrations <ef-paths>`. The full id (timestamp + name) is `<New>`.

## 4. Get the SQL, both directions
Write to files in the scratchpad with `-o`; stdout is mixed with debug logs.
- Up: `dotnet ef migrations script <Previous> <New> -o <up.sql> <ef-paths>`
- Down: `dotnet ef migrations script <New> <Previous> -o <down.sql> <ef-paths>`

## 5. Review
Read the migration `.cs`, both SQL files and `git diff` of the ModelSnapshot. Give every item **OK** or **Risk** with the statement that causes it.

| # | Check | Look for (PostgreSQL) |
|---|---|---|
| 1 | Table rewrite | `ALTER COLUMN ... TYPE` (widening `varchar` or `varchar` → `text` is free); `ADD COLUMN` with a volatile default such as `gen_random_uuid()`. A constant default does not rewrite |
| 2 | Long lock | `CREATE INDEX` without `CONCURRENTLY` on a populated table (EF: `IsCreatedConcurrently()`); a new FK or CHECK on a large table (alternative: `NOT VALID`, then `VALIDATE CONSTRAINT`); `SET NOT NULL` scans the table under an exclusive lock |
| 3 | Data loss | `DROP COLUMN`, `DROP TABLE`, shorter length, lower precision. A rename generated as drop + add must become `RenameColumn`/`RenameTable` |
| 4 | `NOT NULL` on existing rows | What do existing rows get? A generated `''`, `0` or empty `Guid` is rarely a correct value: backfill first, then set `NOT NULL` |
| 5 | Down is complete | Reverses every Up step in the opposite order; say which data it cannot bring back |
| 6 | Snapshot | Only the intended change; no unrelated table, column, nullability or type change |

If something is wrong, fix the model or configuration, run `dotnet ef migrations remove <ef-paths>` (only for this new, unapplied and uncommitted migration), and go back to step 3. Hand-edit the migration only for what the model cannot express, such as a backfill. Never edit or remove a committed migration.

## 6. Verify
1. `has-pending-model-changes` now returns 0.
2. Run the integration tests (needs Docker): `dotnet test SalesPlatform.slnx --filter "FullyQualifiedName~Ordering.IntegrationTests"`. They apply all migrations from zero on an empty PostgreSQL, so they do **not** prove checks 1 to 4 for existing rows.
3. If Docker is unavailable, report the tests as not run.

## 7. Report
- The Up SQL in full, and the Down SQL if it is not a plain reversal.
- The checklist table with OK / Risk and the reason.
- Test result, changed files, and a recommendation: ready, or what to change first.
- State that the migration was not applied to the local database. Do not commit.
