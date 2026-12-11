using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;
using Ordering.IntegrationTests.Idempotency;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>US1: a valid order over real HTTP is stored with its event and its key.</summary>
public class PlaceOrderTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Fact]
    public async Task Valid_order_is_created_with_location_and_stored_as_pending()
    {
        var customerId = Guid.NewGuid();

        using var response = await PostAsync(Factory.CreateClient(), "us1-created", Valid(customerId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var orderId = await OrderIdAsync(response);
        Assert.Equal($"/api/orders/{orderId}", response.Headers.Location?.OriginalString);
        Assert.False(response.Headers.Contains(ReplayedHeader));

        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
        using var scope = Factory.Services.CreateScope();
        var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(new OrderId(orderId), default);
        Assert.NotNull(order);
        Assert.Equal(customerId, order.CustomerId.Value);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(order.ShippingAddress, order.BillingAddress);   // no billing address → copy of shipping
    }

    [Fact]
    public async Task Total_is_the_sum_of_all_items_in_one_currency()
    {
        var body = WithItems(null, Item(unitPrice: 1250.50m, quantity: 2), Item(unitPrice: 99.99m, quantity: 3));

        using var response = await PostAsync(Factory.CreateClient(), "us1-total", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var scope = Factory.Services.CreateScope();
        var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
            .GetByIdAsync(new OrderId(await OrderIdAsync(response)), default);
        Assert.Equal(2, order!.Items.Count);
        Assert.Equal(Money.Create(1250.50m * 2 + 99.99m * 3, "IRR"), order.TotalAmount);
    }

    [Fact]
    public async Task Exactly_one_OrderPlaced_event_is_written_with_its_EventId_as_the_outbox_Id()
    {
        // FR-003: the event is recorded for other services in the same transaction as the order.
        using var response = await PostAsync(Factory.CreateClient(), "us1-event", Valid());
        var orderId = await OrderIdAsync(response);

        using var scope = Factory.Services.CreateScope();
        var message = Assert.Single(await scope.ServiceProvider.GetRequiredService<OrderingDbContext>()
            .Set<OutboxMessage>().AsNoTracking().ToListAsync());
        Assert.Equal(typeof(OrderPlacedDomainEvent).FullName, message.EventType);

        using var payload = JsonDocument.Parse(message.Payload);
        Assert.Equal(message.Id, Property(payload.RootElement, "EventId").GetGuid());
        Assert.Contains(orderId.ToString(), message.Payload, StringComparison.OrdinalIgnoreCase);
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.EnumerateObject().Single(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
}
