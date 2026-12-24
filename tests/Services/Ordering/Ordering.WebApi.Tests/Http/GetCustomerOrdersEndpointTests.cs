using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ordering.ApplicationService.Features.Orders.Queries;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// GET /api/orders: query string → query → response body (contracts/orders.openapi.yaml). Only the format of the values is
/// checked here (spec 002 R10); limits are the validator's, which the scripted bus does not run.
/// </summary>
public class GetCustomerOrdersEndpointTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    private const string MalformedCustomerId = "شناسه مشتری باید یک UUID معتبر باشد.";
    private const string MalformedPage = "شماره صفحه باید یک عدد صحیح باشد.";
    private const string MalformedPageSize = "اندازه صفحه باید یک عدد صحیح باشد.";

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Page_is_returned_with_the_contract_field_names()
    {
        var customerId = Guid.NewGuid();

        using var response = await _client.GetAsync($"/api/orders?customerId={customerId}&page=2&pageSize=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(new GetCustomerOrdersQuery(customerId, 2, 2), factory.DispatchedQueries);
        Assert.False(response.Headers.Contains("ETag"));

        // Written out on purpose: the field names are the contract.
        var expected = JsonNode.Parse("""
            {
              "page": 2,
              "pageSize": 2,
              "totalCount": 3,
              "items": [
                { "orderId": "5b2e8c71-0d4f-4a3e-b9c6-7e1f2a3d4c5b", "status": "Cancelled", "totalAmount": 1500.25,
                  "currency": "IRR", "itemCount": 4, "createdAt": "2026-12-18T09:45:00+00:00" }
              ]
            }
            """);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(body)), body);
    }

    [Fact]
    public async Task Without_page_and_page_size_the_first_page_of_the_default_size_is_requested()
    {
        var customerId = Guid.NewGuid();

        using var response = await _client.GetAsync($"/api/orders?customerId={customerId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(new GetCustomerOrdersQuery(customerId, 1, 20), factory.DispatchedQueries);
    }

    [Fact]
    public async Task Missing_customer_id_is_sent_as_empty_for_the_validator_to_refuse()
    {
        using var response = await _client.GetAsync("/api/orders?page=3&pageSize=7");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);   // the scripted bus has no validator
        Assert.Contains(new GetCustomerOrdersQuery(Guid.Empty, 3, 7), factory.DispatchedQueries);
    }

    [Theory]
    [InlineData("-1", -1)]
    [InlineData("-2147483648", int.MinValue)]
    [InlineData("0", 0)]
    public async Task Negative_and_zero_numbers_pass_the_format_check_and_reach_the_validator(string value, int expected)
    {
        var customerId = Guid.NewGuid();

        using var response = await _client.GetAsync($"/api/orders?customerId={customerId}&page={value}&pageSize={value}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(new GetCustomerOrdersQuery(customerId, expected, expected), factory.DispatchedQueries);
    }

    [Fact]
    public async Task Every_malformed_value_is_reported_in_one_400_under_its_own_name()
    {
        var before = factory.DispatchedQueries.Count;

        using var response = await _client.GetAsync("/api/orders?customerId=abc&page=x&pageSize=1.5");

        var errors = await ValidationErrorsAsync(response);
        Assert.Equal(
            [("customerId", MalformedCustomerId), ("page", MalformedPage), ("pageSize", MalformedPageSize)],
            errors);
        Assert.Equal(before, factory.DispatchedQueries.Count);
    }

    [Theory]
    [InlineData("page", "abc", MalformedPage)]
    [InlineData("page", "", MalformedPage)]
    [InlineData("page", "2147483648", MalformedPage)]      // int.MaxValue + 1
    [InlineData("page", "1e3", MalformedPage)]
    [InlineData("page", "%20", MalformedPage)]           // a space
    [InlineData("pageSize", "abc", MalformedPageSize)]
    [InlineData("pageSize", "", MalformedPageSize)]
    [InlineData("pageSize", "99999999999", MalformedPageSize)]
    [InlineData("customerId", "", MalformedCustomerId)]
    [InlineData("customerId", "3f1c2b9e6a1d4c399f1e2d7a5b8c0e11", MalformedCustomerId)]   // a Guid for .NET, not the contract's uuid
    public async Task Malformed_value_is_a_400_under_its_name_and_is_never_dispatched(string field, string value, string message)
    {
        var before = factory.DispatchedQueries.Count;
        var query = field == "customerId" ? $"customerId={value}" : $"customerId={Guid.NewGuid()}&{field}={value}";

        using var response = await _client.GetAsync($"/api/orders?{query}");

        Assert.Equal([(field, message)], await ValidationErrorsAsync(response));
        Assert.Equal(before, factory.DispatchedQueries.Count);
    }

    private static async Task<List<(string Field, string Message)>> ValidationErrorsAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"Expected 400, got {(int)response.StatusCode}: {text}");
        using var problem = JsonDocument.Parse(text);
        Assert.Equal("urn:salesplatform:problem:validation", problem.RootElement.GetProperty("type").GetString());
        return
        [
            .. problem.RootElement.GetProperty("errors").EnumerateObject()
                .Select(e => (e.Name, Assert.Single(e.Value.EnumerateArray()).GetString()!))
        ];
    }
}
