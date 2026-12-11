using Framework.Application.Idempotency;
using Framework.Application.Persistence;
using Framework.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ordering.DataAccess.Ef.Configurations;
using Ordering.DataAccess.Idempotency;
using Ordering.Domain.Models.Orders.Entities;

namespace Ordering.DataAccess.Base
{
    /// <summary>
    /// Commits one request's changes in a single <c>SaveChanges</c>. When an idempotent command is pending
    /// (ADR-0013), its record is added to the same save, so the order, its outbox rows and the key are written
    /// together or not at all.
    /// </summary>
    public sealed class UnitOfWork(OrderingDbContext dbContext,
                                   IdempotencyContext idempotencyContext,
                                   TimeProvider timeProvider) : IUnitOfWork
    {
        // The pending command whose record is already in the change tracker; later commits in the scope skip it.
        private PendingIdempotencyRecord? _recordAddedFor;
        private const string UniqueViolation = "23505";

        public async Task<int> CommitAsync(CancellationToken cancellationToken = default)
        {
            AddPendingIdempotencyRecord();

            try
            {
                return await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsIdempotencyKeyConflict(ex))
            {
                // Another request committed the same (customer, key) first; the decorator answers from its record.
                throw new IdempotencyKeyConflictException(
                    "An idempotency record with the same customer and key was committed concurrently.", ex);
            }
        }

        private void AddPendingIdempotencyRecord()
        {
            var pending = idempotencyContext.Pending;
            if (pending is null || ReferenceEquals(pending, _recordAddedFor))
                return;

            // Interceptors and SaveChanges detect changes later; the new roots must be visible now.
            dbContext.ChangeTracker.DetectChanges();

            var newRoots = dbContext.ChangeTracker.Entries()
                    .Where(e => e.State == EntityState.Added && e.Entity is IAggregateRoot)
                    .Select(e => e.Entity)
                    .ToList();

            // The record says which order the key produced. With zero or several candidates there is no right answer,
            // so the commit fails before anything is written instead of guessing.
            if (newRoots.Count != 1)
            {
                throw new InvalidOperationException(
                    $"An idempotent command must create exactly one aggregate root in its unit of work, but found {newRoots.Count}. " +
                    "Nothing was saved.");
            }

            if (newRoots[0] is not Order order)
            {
                throw new InvalidOperationException(
                    $"An idempotent command must create an {nameof(Order)}, but it created a {newRoots[0].GetType().Name}. " +
                    "Nothing was saved.");
            }

            dbContext.IdempotencyRecords.Add(new IdempotencyRecord(
                pending.Scope, pending.Key, pending.Fingerprint, order.Id, timeProvider.GetUtcNow()));
            _recordAddedFor = pending;
        }

        private static bool IsIdempotencyKeyConflict(DbUpdateException exception) =>
            exception.InnerException is PostgresException
            {
                SqlState: UniqueViolation,
                ConstraintName: IdempotencyRecordConfiguration.PrimaryKeyName
            };
    }
}
