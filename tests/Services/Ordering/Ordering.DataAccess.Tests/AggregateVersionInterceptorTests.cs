using Microsoft.EntityFrameworkCore;
using Ordering.DataAccess.Base;
using Ordering.DataAccess.Ef.Repositories;
using Ordering.DataAccess.Interceptors;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.DataAccess.Tests;

/// <summary>
/// Version bookkeeping of <see cref="AggregateVersionInterceptor"/>. Uses the InMemory provider so it runs in CI
/// without a database; the real conflict detection (WHERE "Version" = @original) is covered by the PostgreSQL tests
/// in Ordering.WebApi.Tests.
/// </summary>
public class AggregateVersionInterceptorTests
{
    private readonly string _databaseName = Guid.NewGuid().ToString();

    private OrderingDbContext NewContext() =>
        new(new DbContextOptionsBuilder<OrderingDbContext>()
            .UseInMemoryDatabase(_databaseName)
            .AddInterceptors(new OutboxDomainEventInterceptor(), new AggregateVersionInterceptor())
            .Options);

    private static OrderItemInput Item(decimal price = 10m, int quantity = 1, ProductId? productId = null, ProductVariantId? variantId = null) =>
        new(productId ?? ProductId.New(), variantId ?? ProductVariantId.New(), "Product", "sku-1", Money.Create(price, "IRR"), Quantity.Create(quantity));

    private async Task<OrderId> SaveNewOrderAsync()
    {
        await using var context = NewContext();
        var order = Order.Create(
            CustomerId.New(),
            Address.Create("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            [Item(price: 20m, quantity: 2)],
            DateTimeOffset.UtcNow);

        await new OrderRepository(context).AddAsync(order);
        await new UnitOfWork(context).SaveChangesAsync();
        return order.Id;
    }

    private async Task<long> ReloadVersionAsync(OrderId id)
    {
        await using var context = NewContext();
        return (await new OrderRepository(context).GetByIdAsync(id))!.Version;
    }

    [Fact]
    public async Task New_order_is_saved_with_version_1()
    {
        var id = await SaveNewOrderAsync();

        Assert.Equal(1, await ReloadVersionAsync(id));
    }

    [Fact]
    public async Task Root_change_increments_version()
    {
        var id = await SaveNewOrderAsync();

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            order.Confirm();
            await context.SaveChangesAsync();
            Assert.Equal(2, order.Version);
        }

        Assert.Equal(2, await ReloadVersionAsync(id));
    }

    [Fact]
    public async Task Change_to_a_single_item_only_increments_root_version()
    {
        var id = await SaveNewOrderAsync();

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            var item = order.Items.Single();

            // No domain operation changes only an item today (AddItem also changes TotalAmount), so the item row is
            // changed directly through EF to prove the root is versioned even when EF sees the Order itself unchanged.
            context.Entry(item).Property(i => i.Quantity).CurrentValue = Quantity.Create(5);
            Assert.Equal(EntityState.Unchanged, context.Entry(order).State);

            await context.SaveChangesAsync();
        }

        Assert.Equal(2, await ReloadVersionAsync(id));
    }

    [Fact]
    public async Task Adding_to_an_existing_item_increments_version_exactly_once()
    {
        var id = await SaveNewOrderAsync();

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            var existing = order.Items.Single();

            // changes the item's Quantity and the owned TotalAmount; both resolve to the same root
            order.AddItem(Item(price: 20m, quantity: 1, existing.ProductId, existing.ProductVariantId));
            await context.SaveChangesAsync();
        }

        Assert.Equal(2, await ReloadVersionAsync(id));
    }

    [Fact]
    public async Task New_item_increments_version()
    {
        var id = await SaveNewOrderAsync();

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            order.AddItem(Item(price: 5m));
            await context.SaveChangesAsync();
        }

        Assert.Equal(2, await ReloadVersionAsync(id));
    }

    [Fact]
    public async Task Save_without_changes_keeps_version()
    {
        var id = await SaveNewOrderAsync();

        await using (var context = NewContext())
        {
            _ = await new OrderRepository(context).GetByIdAsync(id);
            await context.SaveChangesAsync();
        }

        Assert.Equal(1, await ReloadVersionAsync(id));
    }

    [Fact]
    public async Task Version_is_computed_from_the_original_value_so_a_retried_save_does_not_double_increment()
    {
        var id = await SaveNewOrderAsync();

        await using var context = NewContext();
        var order = (await new OrderRepository(context).GetByIdAsync(id))!;
        order.Confirm();

        // simulate the execution strategy running the interceptor twice for the same pending changes
        AggregateVersionInterceptor.BumpChangedAggregateVersions(context);
        AggregateVersionInterceptor.BumpChangedAggregateVersions(context);

        Assert.Equal(2, context.Entry(order).Property(o => o.Version).CurrentValue);
        Assert.Equal(1, context.Entry(order).Property(o => o.Version).OriginalValue);
    }
}
