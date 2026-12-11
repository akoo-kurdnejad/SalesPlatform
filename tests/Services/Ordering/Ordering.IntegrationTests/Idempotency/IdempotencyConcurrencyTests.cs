using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using static Ordering.IntegrationTests.Idempotency.IdempotencyTestData;

namespace Ordering.IntegrationTests.Idempotency;

/// <summary>
/// Two requests with the same key at the same time (R6). Both miss the lookup, both insert; PostgreSQL makes the
/// second insert wait on the primary key until the first commits and then fails it with 23505. The unit of work turns
/// that into <see cref="IdempotencyKeyConflictException"/> and the decorator answers from the committed record.
/// </summary>
public class IdempotencyConcurrencyTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Fact]
    public async Task Concurrent_requests_with_one_key_create_one_order_and_both_get_its_id()
    {
        var rendezvous = new SaveChangesRendezvous(parties: 2);
        await using var factory = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<OrderingDbContext>(options => options.AddInterceptors(rendezvous))));

        var command = Command("concurrent-key", Guid.NewGuid());

        var results = await Task.WhenAll(DispatchAsync(factory, command), DispatchAsync(factory, command with { }));

        Assert.True(rendezvous.AllArrived, "both requests must reach SaveChanges before either commits");
        Assert.Equal(results[0].OrderId, results[1].OrderId);
        // The loser found nothing before saving, so its replay can only come from the conflict path.
        Assert.Single(results, r => r.WasReplayed);
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Deleting_the_order_deletes_its_record_and_frees_the_key()
    {
        // FR-015: the key is kept exactly as long as the order exists (ON DELETE CASCADE).
        var command = Command("deleted-order-key", Guid.NewGuid());
        var first = await DispatchAsync(Factory, command);

        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database
                .ExecuteSqlRawAsync("""DELETE FROM "Ordering"."Orders";""");
        }

        Assert.Equal(0, (await CountRowsAsync(Factory)).IdempotencyRecords);

        var second = await DispatchAsync(Factory, command);
        Assert.False(second.WasReplayed);
        Assert.NotEqual(first.OrderId, second.OrderId);
        Assert.Equal(second.OrderId, Assert.Single(await RecordsAsync(Factory)).ResultId.Value);
    }

    private static async Task<(Guid OrderId, bool WasReplayed)> DispatchAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, PlaceOrderCommand command)
    {
        await Task.Yield();   // run both dispatches concurrently, not one after the other up to the first await
        using var scope = factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        var id = await bus.DispatchAsync<PlaceOrderCommand, Guid>(command);

        return (id, scope.ServiceProvider.GetRequiredService<IdempotencyContext>().WasReplayed);
    }

    /// <summary>
    /// Holds the first <c>parties</c> calls to <c>SaveChanges</c> until all of them have arrived, so every request has
    /// already passed the idempotency lookup before any of them writes.
    /// </summary>
    private sealed class SaveChangesRendezvous(int parties) : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public bool AllArrived => _allArrived.Task.IsCompletedSuccessfully;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var arrived = Interlocked.Increment(ref _arrived);
            if (arrived == parties)
                _allArrived.SetResult();

            if (arrived <= parties)
                await _allArrived.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            return result;
        }
    }
}
