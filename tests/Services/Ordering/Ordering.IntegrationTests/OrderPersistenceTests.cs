using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.Common;
using Ordering.DataAccess;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.IntegrationTests;

/// <summary>
/// Save → reload → mutate → save through the real mapping (owned types, value converters, backing fields),
/// repository, unit of work and interceptors, against PostgreSQL. Each block is its own scope = its own DbContext.
/// </summary>
public class OrderPersistenceTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private static OrderItemInput Item(decimal price = 10m, int quantity = 1) =>
        new(ProductId.New(), ProductVariantId.New(), "Product", "sku-1", Money.Create(price, "IRR"), Quantity.Create(quantity));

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

    [Fact]
    public async Task Saved_order_is_reloaded_with_items_value_objects_and_status()
    {
        var id = await SaveNewOrderAsync();

        using var scope = Factory.Services.CreateScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default);

        Assert.NotNull(loaded);
        Assert.Equal(OrderStatus.Pending, loaded.Status);
        Assert.Equal(Money.Create(40m, "IRR"), loaded.TotalAmount);
        var item = Assert.Single(loaded.Items);
        Assert.Equal(2, item.Quantity.Value);
        Assert.Equal("SKU-1", item.Sku);
        Assert.Equal(loaded.ShippingAddress, loaded.BillingAddress);
        Assert.NotSame(loaded.ShippingAddress, loaded.BillingAddress);   // two owned instances, two column sets
        Assert.Equal(string.Empty, loaded.ShippingAddress.Province);     // null province stored as '' (NOT NULL column)
    }

    [Fact]
    public async Task Placing_an_order_writes_one_outbox_message()
    {
        await SaveNewOrderAsync();

        using var scope = Factory.Services.CreateScope();
        var outbox = await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Set<OutboxMessage>().ToListAsync();

        Assert.Single(outbox);
    }

    [Fact]
    public async Task Reloaded_order_can_be_confirmed_and_status_is_persisted()
    {
        var id = await SaveNewOrderAsync();

        using (var scope = Factory.Services.CreateScope())
        {
            var order = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default))!;
            order.Confirm();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        using (var scope = Factory.Services.CreateScope())
        {
            var order = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default))!;
            Assert.Equal(OrderStatus.Confirmed, order.Status);

            // the state derived from the persisted status enforces the lifecycle
            Assert.Throws<OrderingDomainException>(() => order.AddItem(Item()));
            Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Set<OutboxMessage>().CountAsync()); // Placed + Confirmed
        }
    }

    [Fact]
    public async Task Item_added_to_reloaded_order_is_inserted()
    {
        var id = await SaveNewOrderAsync();

        using (var scope = Factory.Services.CreateScope())
        {
            var order = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default))!;
            order.AddItem(Item(price: 5m, quantity: 3));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        using (var scope = Factory.Services.CreateScope())
        {
            var order = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default))!;
            Assert.Equal(2, order.Items.Count);
            Assert.Equal(Money.Create(55m, "IRR"), order.TotalAmount);
        }
    }
}
