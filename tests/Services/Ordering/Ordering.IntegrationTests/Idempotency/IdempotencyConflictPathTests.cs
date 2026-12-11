using System.Data.Common;
using Autofac;
using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using static Ordering.IntegrationTests.Idempotency.IdempotencyTestData;

namespace Ordering.IntegrationTests.Idempotency;

/// <summary>
/// The conflict path of ADR-0013 (R6), step by step and with no timing luck:
/// <list type="number">
/// <item>Request A sends its INSERTs and is held just before its transaction commits.</item>
/// <item>Request B, same customer and key, finds nothing (A is not committed), inserts and waits on the primary key.</item>
/// <item>A is released and commits; B gets 23505, which must lead to <c>FindCommittedAsync</c>.</item>
/// </list>
/// The hold and the store counter exist only in this test's host.
/// </summary>
public class IdempotencyConflictPathTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Second_request_blocked_on_the_key_returns_the_first_order_through_the_conflict_path()
    {
        var command = Command("held-key", Guid.NewGuid());

        var (first, second, lookups) = await RunBlockedPairAsync(command, command with { });

        var a = await first;
        var b = await second;
        Assert.False(a.WasReplayed);
        Assert.True(b.WasReplayed);
        Assert.Equal(a.OrderId, b.OrderId);
        Assert.Equal(1, lookups.FindCommittedCalls);
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
        Assert.Equal(a.OrderId, Assert.Single(await RecordsAsync(Factory)).ResultId.Value);
    }

    [Fact]
    public async Task Second_request_blocked_on_the_key_with_different_content_is_rejected_through_the_conflict_path()
    {
        var customerId = Guid.NewGuid();

        var (first, second, lookups) = await RunBlockedPairAsync(
            Command("held-key", customerId, unitPrice: 100m),
            Command("held-key", customerId, unitPrice: 200m));

        var a = await first;
        var ex = await Assert.ThrowsAsync<IdempotencyKeyReusedException>(() => second);
        Assert.Equal(customerId, ex.Scope);
        Assert.Equal("held-key", ex.Key);
        Assert.Equal(1, lookups.FindCommittedCalls);
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
        Assert.Equal(a.OrderId, Assert.Single(await RecordsAsync(Factory)).ResultId.Value);
    }

    /// <summary>
    /// Starts A and holds it before commit, starts B and waits until PostgreSQL reports B waiting on a lock, then
    /// releases A. Returns both dispatches (not yet observed, so the caller can assert on their outcome).
    /// </summary>
    private async Task<(Task<(Guid OrderId, bool WasReplayed)> First, Task<(Guid OrderId, bool WasReplayed)> Second, LookupCounter Lookups)>
        RunBlockedPairAsync(PlaceOrderCommand firstCommand, PlaceOrderCommand secondCommand)
    {
        var hold = new HoldFirstCommit();
        var lookups = new LookupCounter();
        var factory = new ConflictPathFactory(Fixture.ConnectionString, hold, lookups);

        try
        {
            var first = DispatchAsync(factory, firstCommand);
            await WaitAsync(hold.InsertsSent, first, "request A to send its INSERTs and reach the commit");

            var second = DispatchAsync(factory, secondCommand);
            await WaitUntilABackendWaitsOnALockAsync(second);
            Assert.Equal(0, lookups.FindCommittedCalls);

            hold.Release();
            await Task.WhenAll(first, second).ContinueWith(_ => { }, TaskScheduler.Default);   // observe both, assert in the caller
            return (first, second, lookups);
        }
        finally
        {
            hold.Release();   // never leave A hanging if an assertion above failed
            await factory.DisposeAsync();
        }
    }

    /// <summary>
    /// The real host plus the two test hooks. The decorator is added in <see cref="CreateHost"/>: with minimal
    /// hosting, <c>ConfigureTestContainer</c> callbacks are not applied, and an <c>IServiceCollection</c> registration
    /// would be overridden by the Autofac modules.
    /// </summary>
    private sealed class ConflictPathFactory(string connectionString, HoldFirstCommit hold, LookupCounter lookups)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:OrderingDatabase", connectionString);
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<OrderingDbContext>(options => options.AddInterceptors(hold)));
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureContainer<ContainerBuilder>(container =>
            {
                container.RegisterInstance(lookups);
                container.RegisterDecorator<CountingIdempotencyStore, IIdempotencyStore>();
            });
            return base.CreateHost(builder);
        }
    }

    private static async Task<(Guid OrderId, bool WasReplayed)> DispatchAsync(
        WebApplicationFactory<Program> factory, PlaceOrderCommand command)
    {
        await Task.Yield();
        using var scope = factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        var id = await bus.DispatchAsync<PlaceOrderCommand, Guid>(command);

        return (id, scope.ServiceProvider.GetRequiredService<IdempotencyContext>().WasReplayed);
    }

    private static async Task WaitAsync(Task signal, Task dispatch, string what)
    {
        var finished = await Task.WhenAny(signal, dispatch, Task.Delay(Timeout));
        if (finished == dispatch)
            await dispatch;   // surfaces the dispatch's own exception
        Assert.True(finished == signal, $"Timed out waiting for {what}.");
    }

    /// <summary>B is blocked on A's uncommitted primary-key entry once PostgreSQL shows a backend in a lock wait.</summary>
    private async Task WaitUntilABackendWaitsOnALockAsync(Task second)
    {
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await using var query = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
            connection);

        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (second.IsCompleted)
            {
                await second;   // surfaces an unexpected exception
                Assert.Fail("Request B finished before it was blocked on the key.");
            }

            if ((long)(await query.ExecuteScalarAsync())! > 0)
                return;

            await Task.Delay(20);
        }

        Assert.Fail("Timed out waiting for request B to block on the idempotency key.");
    }

    /// <summary>Holds the first transaction commit (request A's) after its INSERTs were sent, until released.</summary>
    private sealed class HoldFirstCommit : DbTransactionInterceptor
    {
        private readonly TaskCompletionSource _insertsSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly SemaphoreSlim _release = new(0);
        private int _commits;
        private int _released;

        public Task InsertsSent => _insertsSent.Task;

        public void Release()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                _release.Release();
        }

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _commits) == 1)
            {
                _insertsSent.SetResult();
                if (!await _release.WaitAsync(Timeout, cancellationToken))
                    throw new TimeoutException("Request A was held before commit and never released.");
            }

            return result;
        }
    }

    internal sealed class LookupCounter
    {
        private int _findCommittedCalls;

        public int FindCommittedCalls => Volatile.Read(ref _findCommittedCalls);

        public void CountFindCommitted() => Interlocked.Increment(ref _findCommittedCalls);
    }

    /// <summary>Decorates the real store and counts <c>FindCommittedAsync</c>, the call only the conflict path makes.</summary>
    internal sealed class CountingIdempotencyStore(IIdempotencyStore inner, LookupCounter counter) : IIdempotencyStore
    {
        public Task<IdempotencyEntry?> FindAsync(Guid scope, string key, CancellationToken cancellationToken = default) =>
            inner.FindAsync(scope, key, cancellationToken);

        public Task<IdempotencyEntry?> FindCommittedAsync(Guid scope, string key, CancellationToken cancellationToken = default)
        {
            counter.CountFindCommitted();
            return inner.FindCommittedAsync(scope, key, cancellationToken);
        }
    }
}
