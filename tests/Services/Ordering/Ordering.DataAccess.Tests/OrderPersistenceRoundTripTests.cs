using Microsoft.EntityFrameworkCore;
using Ordering.DataAccess.Base;
using Ordering.DataAccess.Ef.Repositories;
using Ordering.DataAccess.Interceptors;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.ValueObjects;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.DataAccess.Tests;

/// <summary>
/// Save → reload → mutate → save through the real mapping, repository and outbox interceptor.
/// InMemory ignores SQL types/constraints but exercises materialization and change tracking.
/// </summary>
public class OrderPersistenceRoundTripTests
{
    private readonly string _databaseName = Guid.NewGuid().ToString();

    private OrderingDbContext NewContext() =>
        new(new DbContextOptionsBuilder<OrderingDbContext>()
            .UseInMemoryDatabase(_databaseName)
            .AddInterceptors(new OutboxDomainEventInterceptor(), new AggregateVersionInterceptor())
            .Options);

    private static OrderItemInput Item(decimal price = 10m, int quantity = 1) =>
        new(ProductId.New(), ProductVariantId.New(), "Product", "sku-1", Money.Create(price, "IRR"), Quantity.Create(quantity));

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

    [Fact]
    public async Task Saved_order_is_reloaded_with_items_value_objects_and_status()
    {
        var id = await SaveNewOrderAsync();

        await using var context = NewContext();
        var loaded = await new OrderRepository(context).GetByIdAsync(id);

        Assert.NotNull(loaded);
        Assert.Equal(OrderStatus.Pending, loaded.Status);
        Assert.Equal(Money.Create(40m, "IRR"), loaded.TotalAmount);
        var item = Assert.Single(loaded.Items);
        Assert.Equal(2, item.Quantity.Value);
        Assert.Equal("SKU-1", item.Sku);
        Assert.Equal(loaded.ShippingAddress, loaded.BillingAddress);
        Assert.Equal(string.Empty, loaded.ShippingAddress.Province);
    }

    [Fact]
    public async Task Placing_an_order_writes_one_outbox_message()
    {
        await SaveNewOrderAsync();

        await using var context = NewContext();
        var outbox = await context.Set<OutboxMessage>().ToListAsync();

        Assert.Single(outbox);
    }

    [Fact]
    public async Task Reloaded_order_can_be_confirmed_and_status_is_persisted()
    {
        var id = await SaveNewOrderAsync();

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            order.Confirm();
            await new UnitOfWork(context).SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            Assert.Equal(OrderStatus.Confirmed, order.Status);

            // the restored state must enforce the lifecycle, not the default Pending state
            Assert.Throws<OrderingDomainException>(() => order.AddItem(Item()));
            Assert.Equal(2, await context.Set<OutboxMessage>().CountAsync()); // Placed + Confirmed
        }
    }

    [Fact]
    public async Task Item_added_to_reloaded_order_is_inserted()
    {
        var id = await SaveNewOrderAsync();

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            order.AddItem(Item(price: 5m, quantity: 3));
            await new UnitOfWork(context).SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var order = (await new OrderRepository(context).GetByIdAsync(id))!;
            Assert.Equal(2, order.Items.Count);
            Assert.Equal(Money.Create(55m, "IRR"), order.TotalAmount);
        }
    }
}
