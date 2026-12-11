using Framework.Application.Idempotency;
using Framework.Application.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess;
using Ordering.DataAccess.Idempotency;
using Ordering.Domain.Models.Orders.Repository;
using static Ordering.IntegrationTests.Idempotency.IdempotencyTestData;

namespace Ordering.IntegrationTests.Idempotency;

/// <summary>
/// <c>UnitOfWork</c> writes the pending idempotency record in the same <c>SaveChanges</c> as the order and its outbox
/// rows (ADR-0013). It refuses to guess which order the key produced: zero or several new aggregate roots fail the
/// commit before anything is written.
/// </summary>
public class UnitOfWorkIdempotencyTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string Fingerprint = "v1:0000000000000000000000000000000000000000000000000000000000000000";

    [Fact]
    public async Task Pending_record_without_a_new_order_fails_the_commit_and_writes_nothing()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IdempotencyContext>().Begin(Guid.NewGuid(), "key-1", Fingerprint);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync());
            Assert.Contains("found 0", ex.Message);
        }

        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Pending_record_with_two_new_orders_fails_the_commit_and_writes_nothing()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            await repository.AddAsync(NewOrder(), default);
            await repository.AddAsync(NewOrder(), default);
            scope.ServiceProvider.GetRequiredService<IdempotencyContext>().Begin(Guid.NewGuid(), "key-1", Fingerprint);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync());
            Assert.Contains("found 2", ex.Message);
        }

        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Pending_record_is_saved_with_the_one_new_order_and_its_outbox_row()
    {
        var customerId = Guid.NewGuid();
        var order = NewOrder();

        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderRepository>().AddAsync(order, default);
            scope.ServiceProvider.GetRequiredService<IdempotencyContext>().Begin(customerId, "key-1", Fingerprint);

            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        }

        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));

        var record = Assert.Single(await RecordsAsync(Factory));
        Assert.Equal(customerId, record.CustomerId);
        Assert.Equal("key-1", record.Key);
        Assert.Equal(Fingerprint, record.Fingerprint);
        Assert.Equal(order.Id, record.ResultId);
        Assert.NotEqual(default, record.CreatedAt);

        using var check = Factory.Services.CreateScope();
        var stored = await check.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, default);
        Assert.Equal(1, stored!.Version);
    }

    [Fact]
    public async Task Later_commit_in_the_same_scope_does_not_write_the_record_again()
    {
        var order = NewOrder();

        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderRepository>().AddAsync(order, default);
            scope.ServiceProvider.GetRequiredService<IdempotencyContext>().Begin(Guid.NewGuid(), "key-1", Fingerprint);
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.CommitAsync();

            order.Confirm();
            await unitOfWork.CommitAsync();
        }

        Assert.Equal(new RowCounts(1, 2, 1), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Record_added_for_an_existing_order_does_not_bump_the_order_version()
    {
        // The record references Orders(Id) but is not part of the aggregate (T035): adding one must not look like a
        // change to the order.
        var order = NewOrder();
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderRepository>().AddAsync(order, default);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        }

        using (var scope = Factory.Services.CreateScope())
        {
            var loaded = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, default);
            Assert.NotNull(loaded);   // tracked, so the interceptor can see it as the FK principal

            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            db.Add(new IdempotencyRecord(Guid.NewGuid(), "key-1", Fingerprint, order.Id, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        using var check = Factory.Services.CreateScope();
        var stored = await check.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, default);
        Assert.Equal(1, stored!.Version);
    }
}
