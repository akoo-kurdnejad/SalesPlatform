using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Framework.Application.Commands;
using Ordering.ApplicationService.Common;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.WebApi.Tests;

[Collection(PostgresCollection.Name)]
public class PostgresIntegrationTests
{
    private readonly PostgresApiFactory _factory;

    public PostgresIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    [PostgresFact]
    public async Task PlaceOrder_persists_order_items_and_outbox_then_confirm_round_trips()
    {
        await _factory.EnsureDatabaseAsync();

        Guid orderId;
        using (var scope = _factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>();
            orderId = await handler.HandleAsync(new PlaceOrderCommand(
                Guid.NewGuid(),
                new PlaceOrderAddressDTO("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
                null,
                [
                    new PlaceOrderItemDTO(Guid.NewGuid(), Guid.NewGuid(), "Keyboard", "kb-01", 1250.50m, "irr", 2),
                    new PlaceOrderItemDTO(Guid.NewGuid(), Guid.NewGuid(), "Mouse", "ms-01", 99.99m, "IRR", 1)
                ]));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            var order = await repository.GetByIdAsync(new OrderId(orderId), default);

            Assert.NotNull(order);
            Assert.Equal(OrderStatus.Pending, order.Status);
            Assert.Equal(1, order.Version);
            Assert.Equal(2, order.Items.Count);
            Assert.Equal(Money.Create(2600.99m, "IRR"), order.TotalAmount);   // numeric(18,2) round-trip
            Assert.Equal(order.ShippingAddress, order.BillingAddress);

            order.Confirm();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(new OrderId(orderId), default);
            Assert.Equal(OrderStatus.Confirmed, order!.Status);
            Assert.Equal(2, order.Version);

            // other tests share the database, so only this order's messages are counted
            var outbox = (await db.Set<OutboxMessage>().OrderBy(m => m.OccurredOnUtc).ToListAsync())
                .Where(m => m.Payload.Contains(orderId.ToString()))
                .ToList();
            Assert.Equal(2, outbox.Count);
            Assert.EndsWith(nameof(Ordering.Domain.Models.Orders.DomainEvents.OrderPlacedDomainEvent), outbox[0].EventType);
            Assert.EndsWith(nameof(Ordering.Domain.Models.Orders.DomainEvents.OrderConfirmedDomainEvent), outbox[1].EventType);
        }
    }
}
