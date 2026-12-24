using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// POST /api/orders/{id}/confirm: route value → command → response and ETag (contracts/orders.openapi.yaml). No body is read.
/// The scripted bus answers every confirm with the order confirmed at <see cref="ApiTestFactory.LifecycleVersion"/>.
/// </summary>
public class ConfirmOrderEndpointTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Confirmed_order_is_returned_with_its_id_status_and_version_as_a_strong_ETag()
    {
        var id = Guid.NewGuid();

        using var response = await _client.PostAsync($"/api/orders/{id}/confirm", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([$"\"{ApiTestFactory.LifecycleVersion}\""], response.Headers.GetValues("ETag"));
        Assert.Contains(new ConfirmOrderCommand(id), factory.DispatchedCommands);

        // Written out on purpose: the field names are the contract. No "version" in the body.
        var expected = JsonNode.Parse($$"""{ "orderId": "{{id}}", "status": "Confirmed" }""");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(body)), body);
    }

    [Fact]
    public async Task A_body_is_ignored()
    {
        // Confirm reads no body: whatever is sent, even unreadable JSON, changes nothing.
        var id = Guid.NewGuid();

        using var response = await _client.PostAsync($"/api/orders/{id}/confirm", new StringContent("not json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(new ConfirmOrderCommand(id), factory.DispatchedCommands);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("3f1c2b9e6a1d4c399f1e2d7a5b8c0e11")]   // a Guid for .NET, but not the uuid format of the contract
    public async Task Malformed_id_is_a_400_on_id_in_Persian_and_is_never_dispatched(string id)
    {
        var before = factory.DispatchedCommands.OfType<ConfirmOrderCommand>().Count();

        using var response = await _client.PostAsync($"/api/orders/{id}/confirm", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("urn:salesplatform:problem:validation", problem.RootElement.GetProperty("type").GetString());
        var error = Assert.Single(problem.RootElement.GetProperty("errors").EnumerateObject());
        Assert.Equal("id", error.Name);
        Assert.Equal("شناسه سفارش باید یک UUID معتبر باشد.", Assert.Single(error.Value.EnumerateArray()).GetString());
        Assert.Equal(before, factory.DispatchedCommands.OfType<ConfirmOrderCommand>().Count());
    }
}
