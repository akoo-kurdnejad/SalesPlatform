using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ordering.ApplicationService.Features.Orders.Queries;

namespace Ordering.WebApi.Tests.Http;

/// <summary>GET /api/orders/{id}: route value → query → response body and ETag (contracts/orders.openapi.yaml).</summary>
public class GetOrderEndpointTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Order_is_returned_with_the_contract_field_names_and_its_version_only_as_a_strong_ETag()
    {
        using var response = await _client.GetAsync($"/api/orders/{ApiTestFactory.PlacedOrderId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["\"7\""], response.Headers.GetValues("ETag"));
        Assert.Contains(new GetOrderByIdQuery(ApiTestFactory.PlacedOrderId), factory.DispatchedQueries);

        // Written out on purpose: the field names are the contract. No "version" and no "sku".
        var expected = JsonNode.Parse("""
            {
              "orderId": "3f1c2b9e-6a1d-4c39-9f1e-2d7a5b8c0e11",
              "customerId": "7d1f3a52-2c4e-4b8a-9d36-0f5e1c2b3a4d",
              "status": "Cancelled",
              "createdAt": "2026-12-17T08:30:15+00:00",
              "totalAmount": 2801,
              "currency": "IRR",
              "shippingAddress": { "country": "Iran", "province": "", "city": "Tehran", "street": "Valiasr St.", "postalCode": "1234567890" },
              "billingAddress": { "country": "Turkey", "province": "Marmara", "city": "Istanbul", "street": "Istiklal Cd.", "postalCode": "34430" },
              "items": [
                { "productId": "11111111-1111-1111-1111-111111111111", "productVariantId": "22222222-2222-2222-2222-222222222222",
                  "productName": "Keyboard", "unitPrice": 1250.50, "currency": "IRR", "quantity": 2, "lineTotal": 2501 },
                { "productId": "33333333-3333-3333-3333-333333333333", "productVariantId": "44444444-4444-4444-4444-444444444444",
                  "productName": "Mouse", "unitPrice": 100, "currency": "IRR", "quantity": 3, "lineTotal": 300 }
              ],
              "closureReason": "Customer changed their mind."
            }
            """);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(body)), body);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("123")]
    [InlineData("3f1c2b9e-6a1d-4c39-9f1e-2d7a5b8c0e1")]      // one digit short
    [InlineData("3f1c2b9e6a1d4c399f1e2d7a5b8c0e11")]         // a Guid for .NET, but not the uuid format of the contract
    public async Task Malformed_id_is_a_400_on_id_in_Persian_and_is_never_dispatched(string id)
    {
        var before = factory.DispatchedQueries.Count;

        using var response = await _client.GetAsync($"/api/orders/{id}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("urn:salesplatform:problem:validation", problem.RootElement.GetProperty("type").GetString());
        var error = Assert.Single(problem.RootElement.GetProperty("errors").EnumerateObject());
        Assert.Equal("id", error.Name);
        Assert.Equal("شناسه سفارش باید یک UUID معتبر باشد.", Assert.Single(error.Value.EnumerateArray()).GetString());
        Assert.Equal(before, factory.DispatchedQueries.Count);
    }
}
