using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;
using Ordering.IntegrationTests.Idempotency;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>US5: the same key with different content is a caller error; the first order stays as it was.</summary>
public class KeyReuseTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Fact]
    public async Task Same_key_with_different_content_is_rejected_and_the_first_order_is_untouched()
    {
        var client = Factory.CreateClient();
        var body = WithItems(Guid.NewGuid(), Item(unitPrice: 100m, quantity: 1));
        using var first = await PostAsync(client, "us5-reused", body);
        var orderId = new OrderId(await OrderIdAsync(first));
        var before = await SnapshotAsync(orderId);

        var changed = body.DeepClone();
        changed["items"]![0]!["quantity"] = 2;
        using var second = await PostAsync(client, "us5-reused", changed);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, second.StatusCode);
        using var problem = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        Assert.Equal("urn:salesplatform:problem:idempotency-key-reused", problem.RootElement.GetProperty("type").GetString());

        Assert.Equal(before, await SnapshotAsync(orderId));
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Two_customers_may_use_the_same_key()
    {
        // FR-005: keys are unique per customer.
        var client = Factory.CreateClient();

        using var a = await PostAsync(client, "shared-key", Valid(Guid.NewGuid()));
        using var b = await PostAsync(client, "shared-key", Valid(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Created, b.StatusCode);
        Assert.False(WasReplayed(b));
        Assert.NotEqual(await OrderIdAsync(a), await OrderIdAsync(b));
        Assert.Equal(new RowCounts(2, 2, 2), await CountRowsAsync(Factory));
    }

    private async Task<string> SnapshotAsync(OrderId id)
    {
        using var scope = Factory.Services.CreateScope();
        var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, default);
        var items = string.Join(";", order!.Items.OrderBy(i => i.Sku).Select(i => $"{i.ProductId.Value}:{i.Quantity.Value}:{i.UnitPrice.Amount}"));
        return $"{order.Status}|{order.Version}|{order.TotalAmount.Amount} {order.TotalAmount.Currency}|{items}";
    }
}
