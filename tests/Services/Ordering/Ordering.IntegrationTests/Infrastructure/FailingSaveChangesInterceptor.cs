using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Ordering.DataAccess.Idempotency;

namespace Ordering.IntegrationTests.Infrastructure;

/// <summary>
/// Fails the first <c>SaveChanges</c> that would insert an idempotency record, i.e. the save of a new order with its
/// key (SC-002). Nothing reaches the database. Later saves pass untouched. Test-only.
/// </summary>
public sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
{
    private int _failed;

    public bool HasFailed => Volatile.Read(ref _failed) == 1;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var context = eventData.Context!;
        context.ChangeTracker.DetectChanges();

        var insertsRecord = context.ChangeTracker.Entries<IdempotencyRecord>().Any(e => e.State == EntityState.Added);
        if (insertsRecord && Interlocked.Exchange(ref _failed, 1) == 0)
            throw new SimulatedStorageFailureException("Simulated storage failure while saving the order.");

        return ValueTask.FromResult(result);
    }
}
