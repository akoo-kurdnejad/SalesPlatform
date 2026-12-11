using System.Net;
using Ordering.IntegrationTests.Idempotency;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>US2 and SC-001 (sequential): repeating a request with its key never creates a second order.</summary>
public class IdempotentReplayTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Fact]
    public async Task Repeated_request_gets_the_same_response_marked_as_replayed()
    {
        var client = Factory.CreateClient();
        var body = Valid();

        using var first = await PostAsync(client, "us2-replay", body);
        using var second = await PostAsync(client, "us2-replay", body);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.False(WasReplayed(first));
        Assert.True(WasReplayed(second));
    }

    [Fact]
    public async Task Twenty_sequential_repeats_create_exactly_one_order()
    {
        var client = Factory.CreateClient();
        var body = Valid();
        var orderIds = new List<Guid>();

        for (var i = 0; i < 20; i++)
        {
            using var response = await PostAsync(client, "sc001-sequential", body);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            orderIds.Add(await OrderIdAsync(response));
        }

        Assert.Single(orderIds.Distinct());
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Same_amount_written_with_a_different_scale_is_still_a_replay()
    {
        // R4: the fingerprint compares values, not JSON text; 1.50 and 1.5 are the same price.
        var client = Factory.CreateClient();
        var customerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var withScale = WithItems(customerId, Item(unitPrice: 1.50m, productId: productId));
        var withoutScale = withScale.DeepClone();
        withoutScale["items"]![0]!["unitPriceAmount"] = 1.5m;
        Assert.Contains("1.50", withScale.ToJsonString());
        Assert.DoesNotContain("1.50", withoutScale.ToJsonString());

        using var first = await PostAsync(client, "r4-scale", withScale);
        using var second = await PostAsync(client, "r4-scale", withoutScale);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.True(WasReplayed(second));
        Assert.Equal(await OrderIdAsync(first), await OrderIdAsync(second));
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }
}
