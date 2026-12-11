using Framework.Application.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ordering.DataAccess.Idempotency
{
    /// <summary>
    /// Reads stored idempotency records (ADR-0013). <see cref="FindAsync"/> uses the request's DbContext;
    /// <see cref="FindCommittedAsync"/> uses a new scope, because after a failed <c>SaveChanges</c> the request's
    /// DbContext still tracks the rejected order and its transaction outcome is not a reliable view.
    /// </summary>
    internal sealed class IdempotencyStore(OrderingDbContext dbContext, IServiceScopeFactory scopeFactory) : IIdempotencyStore
    {
        public Task<IdempotencyEntry?> FindAsync(Guid scope, string key, CancellationToken cancellationToken = default) =>
            FindAsync(dbContext, scope, key, cancellationToken);

        public async Task<IdempotencyEntry?> FindCommittedAsync(Guid scope, string key, CancellationToken cancellationToken = default)
        {
            await using var freshScope = scopeFactory.CreateAsyncScope();
            var freshContext = freshScope.ServiceProvider.GetRequiredService<OrderingDbContext>();

            return await FindAsync(freshContext, scope, key, cancellationToken);
        }

        private static async Task<IdempotencyEntry?> FindAsync(
            OrderingDbContext context, Guid scope, string key, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(key);

            var record = await context.IdempotencyRecords
                .AsNoTracking()
                .Where(r => r.CustomerId == scope && r.Key == key)
                .Select(r => new { r.Fingerprint, r.ResultId })
                .SingleOrDefaultAsync(cancellationToken);

            return record is null ? null : new IdempotencyEntry(record.Fingerprint, record.ResultId.Value);
        }
    }
}
