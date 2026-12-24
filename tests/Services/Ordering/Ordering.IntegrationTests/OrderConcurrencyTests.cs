using Framework.Application.Commands;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Exception;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.IntegrationTests;

/// <summary>
/// Optimistic concurrency and state loading against real PostgreSQL. Each "session" is its own DI scope, i.e. its own
/// DbContext, exactly like two concurrent HTTP requests.
/// </summary>
public class OrderConcurrencyTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid VariantId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private async Task<OrderId> PlaceOrderAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>();
        var id = await handler.HandleAsync(new PlaceOrderCommand(
            Guid.NewGuid().ToString("N"),
            Guid.NewGuid(),
            new PlaceOrderAddressDTO("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            [new PlaceOrderItemDTO(ProductId, VariantId, "Keyboard", "kb-01", 100m, "IRR", 1)]));
        return new OrderId(id);
    }

    /// <summary>One unit of work: its own scope and DbContext, with the order loaded through the repository.</summary>
    private sealed class Session : IDisposable
    {
        private readonly IServiceScope _scope;
        public OrderingDbContext Db { get; }
        public Order Order { get; }

        private Session(IServiceScope scope, OrderingDbContext db, Order order) => (_scope, Db, Order) = (scope, db, order);

        public static async Task<Session> OpenAsync(OrderingApiFactory factory, OrderId id)
        {
            var scope = factory.Services.CreateScope();
            var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default);
            return new Session(scope, scope.ServiceProvider.GetRequiredService<OrderingDbContext>(), order!);
        }

        /// <summary>
        /// Changes only the item row. No domain operation does this today (AddItem also changes TotalAmount),
        /// so it is done through EF to prove that an item-only change still checks the aggregate version.
        /// </summary>
        public void ChangeOnlyTheItem(int quantity) =>
            Db.Entry(Order.Items.Single()).Property(i => i.Quantity).CurrentValue = Quantity.Create(quantity);

        public Task<int> SaveAsync() => Db.SaveChangesAsync();

        public void Dispose() => _scope.Dispose();
    }

    private async Task<Order> ReloadAsync(OrderId id)
    {
        using var session = await Session.OpenAsync(Factory, id);
        return session.Order;
    }

    private static OrderItemInput SameProduct(int quantity) =>
        new(new ProductId(ProductId), new ProductVariantId(VariantId), "Keyboard", "kb-01", Money.Create(100m, "IRR"), Quantity.Create(quantity));

    [Fact]
    public async Task Two_contexts_changing_the_order_the_second_gets_a_concurrency_exception()
    {
        var id = await PlaceOrderAsync();
        using var first = await Session.OpenAsync(Factory, id);
        using var second = await Session.OpenAsync(Factory, id);

        first.Order.Confirm();
        await first.SaveAsync();

        second.Order.Cancel("customer");
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(second.SaveAsync);

        var reloaded = await ReloadAsync(id);
        Assert.Equal(OrderStatus.Confirmed, reloaded.Status);
        Assert.Equal(2, reloaded.Version);
    }

    [Fact]
    public async Task Item_only_change_is_rejected_when_the_order_changed_concurrently()
    {
        var id = await PlaceOrderAsync();
        using var first = await Session.OpenAsync(Factory, id);
        using var second = await Session.OpenAsync(Factory, id);

        first.Order.Confirm();
        await first.SaveAsync();

        // Without the root version bump this UPDATE would touch only "OrderItems" and silently succeed,
        // changing the items of an order that is already confirmed.
        second.ChangeOnlyTheItem(quantity: 7);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(second.SaveAsync);

        var reloaded = await ReloadAsync(id);
        Assert.Equal(1, reloaded.Items.Single().Quantity.Value);
    }

    [Fact]
    public async Task Order_change_is_rejected_after_a_concurrent_item_only_change()
    {
        var id = await PlaceOrderAsync();
        using var first = await Session.OpenAsync(Factory, id);
        using var second = await Session.OpenAsync(Factory, id);

        first.ChangeOnlyTheItem(quantity: 3);
        await first.SaveAsync();

        second.Order.Confirm();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(second.SaveAsync);

        var reloaded = await ReloadAsync(id);
        Assert.Equal(OrderStatus.Pending, reloaded.Status);
        Assert.Equal(3, reloaded.Items.Single().Quantity.Value);
        Assert.Equal(2, reloaded.Version);
    }

    [Fact]
    public async Task Two_concurrent_item_only_changes_the_second_gets_a_concurrency_exception()
    {
        var id = await PlaceOrderAsync();
        using var first = await Session.OpenAsync(Factory, id);
        using var second = await Session.OpenAsync(Factory, id);

        first.ChangeOnlyTheItem(quantity: 4);
        await first.SaveAsync();

        second.ChangeOnlyTheItem(quantity: 9);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(second.SaveAsync);

        Assert.Equal(4, (await ReloadAsync(id)).Items.Single().Quantity.Value);
    }

    [Fact]
    public async Task Two_concurrent_AddItem_calls_do_not_lose_an_update()
    {
        var id = await PlaceOrderAsync();
        using var first = await Session.OpenAsync(Factory, id);
        using var second = await Session.OpenAsync(Factory, id);

        first.Order.AddItem(SameProduct(quantity: 2));     // 1 + 2
        await first.SaveAsync();

        second.Order.AddItem(SameProduct(quantity: 5));    // based on the stale 1 -> would write 6 and lose the +2
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(second.SaveAsync);

        var reloaded = await ReloadAsync(id);
        Assert.Equal(3, reloaded.Items.Single().Quantity.Value);
        Assert.Equal(Money.Create(300m, "IRR"), reloaded.TotalAmount);
        Assert.Equal(2, reloaded.Version);
    }

    [Theory]
    [InlineData(OrderStatus.Pending, true)]
    [InlineData(OrderStatus.Confirmed, true)]
    [InlineData(OrderStatus.Shipped, false)]
    [InlineData(OrderStatus.Completed, false)]
    [InlineData(OrderStatus.Cancelled, true)]        // a repeated cancel is a no-op success (ADR-0011 Amendment 3)
    [InlineData(OrderStatus.Rejected, false)]
    [InlineData(OrderStatus.StockReserved, false)]   // no state class yet (phase 4): loads, but behaviour throws
    public async Task Order_loaded_by_any_path_behaves_according_to_its_persisted_status(OrderStatus status, bool canBeCancelled)
    {
        var id = await PlaceOrderAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "Ordering"."Orders" SET "Status" = {status.ToString()} WHERE "Id" = {id.Value}""");
        }

        using var loadScope = Factory.Services.CreateScope();
        var context = loadScope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        var loadPaths = new (string Path, Order Order)[]
        {
            ("repository", (await loadScope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default))!),
            ("query without Include", await context.Orders.AsNoTracking().SingleAsync(o => o.Id == id)),
            ("no-tracking query with Include", await context.Orders.AsNoTracking().Include(o => o.Items).SingleAsync(o => o.Id == id)),
        };

        foreach (var (path, order) in loadPaths)
        {
            Assert.True(status == order.Status, $"{path}: status");

            if (canBeCancelled)
            {
                order.Cancel("test");
                Assert.True(OrderStatus.Cancelled == order.Status, $"{path}: cancel allowed");
            }
            else if (status == OrderStatus.StockReserved)
            {
                // No state class: a data/programming error (HTTP 500), not a business-rule violation (ADR-0011 Amendment 2).
                Assert.Throws<UnsupportedOrderStatusException>(() => order.Cancel("test"));
            }
            else
            {
                Assert.Throws<OrderingDomainException>(() => order.Cancel("test"));
            }
        }
    }
}
