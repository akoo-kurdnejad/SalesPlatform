using System.Net;
using System.Text.Json;
using Ordering.IntegrationTests.Idempotency;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>US4: a well-formed request that breaks a business rule → 422, distinguishable from invalid input.</summary>
public class BusinessRuleTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Fact]
    public async Task Items_in_two_currencies_are_a_business_rule_violation_and_store_nothing()
    {
        var body = WithItems(null, Item(currency: "IRR"), Item(currency: "USD"));

        using var response = await PostAsync(Factory.CreateClient(), "us4-currencies", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("urn:salesplatform:problem:business-rule", problem.RootElement.GetProperty("type").GetString());
        Assert.False(problem.RootElement.TryGetProperty("errors", out _));   // not shaped like invalid input
        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Corrected_request_with_the_same_key_is_created()
    {
        var body = WithItems(null, Item(currency: "IRR"), Item(currency: "USD"));
        using (var rejected = await PostAsync(Factory.CreateClient(), "us4-retry", body))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);

        body["items"]![1]!["currency"] = "IRR";
        using var retried = await PostAsync(Factory.CreateClient(), "us4-retry", body);

        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.False(WasReplayed(retried));
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }
}
