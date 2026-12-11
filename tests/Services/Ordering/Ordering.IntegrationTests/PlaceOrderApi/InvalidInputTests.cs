using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ordering.IntegrationTests.Idempotency;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>US3: invalid input → 400 validation with every field error in Persian, and nothing stored.</summary>
public class InvalidInputTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string ValidationType = "urn:salesplatform:problem:validation";

    [Fact]
    public async Task All_field_errors_come_back_in_one_response()
    {
        // SC-004: the caller sees every problem at once, not one per attempt.
        var body = Valid();
        body["customerId"] = Guid.Empty;
        body["items"] = new JsonArray();

        var errors = await PostInvalidAsync("us3-all-errors", body);

        Assert.Contains("customerId", errors.Keys);
        Assert.Contains("items", errors.Keys);
    }

    [Fact]
    public async Task Item_errors_name_the_item_and_its_field()
    {
        var body = WithItems(null, Item(unitPrice: -1m, quantity: 0));

        var errors = await PostInvalidAsync("us3-item-fields", body);

        Assert.Contains("items[0].quantity", errors.Keys);
        Assert.Contains("items[0].unitPriceAmount", errors.Keys);
    }

    [Fact]
    public async Task Rejected_request_stores_nothing_and_the_key_stays_usable()
    {
        // FR-009: a request that failed validation does not consume its key.
        var body = WithItems(null, Item(quantity: 0));
        await PostInvalidAsync("us3-retry", body);
        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));

        body["items"]![0]!["quantity"] = 1;
        using var retried = await PostAsync(Factory.CreateClient(), "us3-retry", body);

        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.False(WasReplayed(retried));
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }

    [Theory]
    [InlineData(null)]                       // missing header (FR-004)
    [InlineData("a.b")]                      // character outside [A-Za-z0-9_-] (FR-016)
    [InlineData("کلید")]
    [InlineData("kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk")]   // 65 characters
    public async Task Missing_or_malformed_key_is_reported_under_the_header_name(string? key)
    {
        var errors = await PostInvalidAsync(key, Valid());

        Assert.Equal(["Idempotency-Key"], errors.Keys);
    }

    [Fact]
    public async Task More_than_fifty_items_is_rejected_on_items()
    {
        var body = WithItems(null, Enumerable.Range(0, 51).Select(_ => Item()).ToArray());

        var errors = await PostInvalidAsync("fr017-items", body);

        Assert.Equal(["items"], errors.Keys);
    }

    [Fact]
    public async Task Quantity_above_one_thousand_is_rejected()
    {
        var errors = await PostInvalidAsync("fr017-quantity", WithItems(null, Item(quantity: 1001)));

        Assert.Equal(["items[0].quantity"], errors.Keys);
    }

    [Fact]
    public async Task Same_product_and_variant_twice_is_rejected_on_the_repeated_line()
    {
        var first = Item();
        var repeated = (JsonObject)first.DeepClone();
        repeated["quantity"] = 2;

        var errors = await PostInvalidAsync("fr018-duplicate", WithItems(null, first, Item(), repeated));

        Assert.Equal(["items[2]"], errors.Keys);
    }

    [Fact]
    public async Task Body_that_is_not_JSON_is_a_validation_problem()
    {
        using var request = PostRaw("not-json", "customerId=1&items=2");
        using var response = await Factory.CreateClient().SendAsync(request);

        await ReadProblemAsync(response);
        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));
    }

    /// <summary>Posts, asserts a 400 validation problem with only non-empty Persian messages and an empty database.</summary>
    private async Task<Dictionary<string, string[]>> PostInvalidAsync(string? key, JsonNode body)
    {
        using var response = await PostAsync(Factory.CreateClient(), key, body);
        var errors = await ReadProblemAsync(response);

        Assert.All(errors.Values.SelectMany(m => m), message =>
        {
            Assert.False(string.IsNullOrWhiteSpace(message));
            Assert.True(message.Any(c => c is >= '؀' and <= 'ۿ'), $"Expected a Persian message: '{message}'");
        });
        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));
        return errors;
    }

    private static async Task<Dictionary<string, string[]>> ReadProblemAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"Expected 400, got {(int)response.StatusCode}: {text}");

        using var problem = JsonDocument.Parse(text);
        Assert.Equal(ValidationType, problem.RootElement.GetProperty("type").GetString());
        return problem.RootElement.GetProperty("errors").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(m => m.GetString()!).ToArray());
    }
}
