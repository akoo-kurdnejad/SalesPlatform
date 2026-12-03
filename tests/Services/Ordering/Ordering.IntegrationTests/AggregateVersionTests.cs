using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.Common;
using Ordering.DataAccess;
using Ordering.DataAccess.Interceptors;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.IntegrationTests;

/// <summary>
/// Version bookkeeping of <see cref="AggregateVersionInterceptor"/> against PostgreSQL (the value actually stored in
/// the "Version" column). Conflict detection between concurrent contexts is in <see cref="OrderConcurrencyTests"/>.
/// </summary>
public class AggregateVersionTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private static OrderItemInput Item(decimal price = 10m, int quantity = 1, ProductId? productId = null, ProductVariantId? variantId = null) =>
        new(productId ?? ProductId.New(), variantId ?? ProductVariantId.New(), "Product", "sku-1", Money.Create(price, "IRR"), Quantity.Create(quantity));

    private async Task<OrderId> SaveNewOrderAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var order = Order.Create(
            CustomerId.New(),
            Address.Create("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            [Item(price: 20m, quantity: 2)],
            DateTimeOffset.UtcNow);

        await scope.ServiceProvider.GetRequiredService<IOrderRepository>().AddAsync(order, default);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        return order.Id;
    }

    /// <summary>Reads the column directly, so the assertion does not depend on EF materialization.</summary>
    private async Task<long> StoredVersionAsync(OrderId id)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        return await db.Database
            .SqlQuery<long>($"""SELECT "Version" AS "Value" FROM "Ordering"."Orders" WHERE "Id" = {id.Value}""")
            .SingleAsync();
    }

    private async Task MutateAsync(OrderId id, Action<Order, OrderingDbContext> change)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var order = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default))!;
        change(order, db);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task New_order_is_saved_with_version_1()
    {
        var id = await SaveNewOrderAsync();

        Assert.Equal(1, await StoredVersionAsync(id));
    }

    [Fact]
    public async Task Root_change_increments_version()
    {
        var id = await SaveNewOrderAsync();

        await MutateAsync(id, (order, _) => order.Confirm());

        Assert.Equal(2, await StoredVersionAsync(id));
    }

    [Fact]
    public async Task Change_to_a_single_item_only_increments_root_version()
    {
        var id = await SaveNewOrderAsync();

        await MutateAsync(id, (order, db) =>
        {
            // No domain operation changes only an item today (AddItem also changes TotalAmount), so the item row is
            // changed directly through EF to prove the root is versioned even when EF sees the Order itself unchanged.
            db.Entry(order.Items.Single()).Property(i => i.Quantity).CurrentValue = Quantity.Create(5);
            Assert.Equal(EntityState.Unchanged, db.Entry(order).State);
        });

        Assert.Equal(2, await StoredVersionAsync(id));
    }

    [Fact]
    public async Task Adding_to_an_existing_item_increments_version_exactly_once()
    {
        var id = await SaveNewOrderAsync();

        // changes the item's Quantity and the owned TotalAmount; both resolve to the same root
        await MutateAsync(id, (order, _) =>
        {
            var existing = order.Items.Single();
            order.AddItem(Item(price: 20m, quantity: 1, existing.ProductId, existing.ProductVariantId));
        });

        Assert.Equal(2, await StoredVersionAsync(id));
    }

    [Fact]
    public async Task New_item_increments_version()
    {
        var id = await SaveNewOrderAsync();

        await MutateAsync(id, (order, _) => order.AddItem(Item(price: 5m)));

        Assert.Equal(2, await StoredVersionAsync(id));
    }

    [Fact]
    public async Task Save_without_changes_keeps_version()
    {
        var id = await SaveNewOrderAsync();

        await MutateAsync(id, (_, _) => { });

        Assert.Equal(1, await StoredVersionAsync(id));
    }

    [Fact]
    public async Task Version_is_computed_from_the_original_value_so_a_retried_save_does_not_double_increment()
    {
        var id = await SaveNewOrderAsync();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var order = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default))!;
        order.Confirm();

        // simulate the execution strategy (EnableRetryOnFailure) running the interceptor twice for the same changes
        AggregateVersionInterceptor.BumpChangedAggregateVersions(db);
        AggregateVersionInterceptor.BumpChangedAggregateVersions(db);

        Assert.Equal(2, db.Entry(order).Property(o => o.Version).CurrentValue);
        Assert.Equal(1, db.Entry(order).Property(o => o.Version).OriginalValue);
    }
}
