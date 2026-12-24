using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// POST /api/orders/{id}/cancel: route value and optional body → command → response and ETag (contracts/orders.openapi.yaml,
/// R11). The scripted bus answers every cancel with the order cancelled at <see cref="ApiTestFactory.LifecycleVersion"/>.
/// </summary>
public class CancelOrderEndpointTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    private const string PayloadTooLargeType = "urn:salesplatform:problem:payload-too-large";
    private const string ValidationType = "urn:salesplatform:problem:validation";

    private readonly HttpClient _client = factory.CreateClient();

    private static string CancelPath(Guid id) => $"/api/orders/{id}/cancel";

    private static HttpRequestMessage Cancel(Guid id, string? json) => new(HttpMethod.Post, CancelPath(id))
    {
        Content = json is null ? null : new StringContent(json, Encoding.UTF8, "application/json")
    };

    private int CancelsFor(Guid id) => factory.DispatchedCommands.OfType<CancelOrderCommand>().Count(c => c.OrderId == id);

    [Fact]
    public async Task Cancelled_order_is_returned_with_its_id_status_and_version_as_a_strong_ETag()
    {
        var id = Guid.NewGuid();

        using var response = await _client.SendAsync(Cancel(id, """{"reason":"Customer changed their mind."}"""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([$"\"{ApiTestFactory.LifecycleVersion}\""], response.Headers.GetValues("ETag"));
        Assert.Contains(new CancelOrderCommand(id, "Customer changed their mind."), factory.DispatchedCommands);

        // Written out on purpose: the field names are the contract. No "version" in the body.
        var expected = JsonNode.Parse($$"""{ "orderId": "{{id}}", "status": "Cancelled" }""");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(body)), body);
    }

    public static TheoryData<string?> BodiesWithoutAReason => new() { null, "{}", """{"reason":null}""" };

    [Theory]
    [MemberData(nameof(BodiesWithoutAReason))]
    public async Task No_body_an_empty_object_and_a_null_reason_all_mean_no_reason(string? json)
    {
        var id = Guid.NewGuid();

        using var response = await _client.SendAsync(Cancel(id, json));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(new CancelOrderCommand(id, null), factory.DispatchedCommands);
    }

    [Fact]
    public async Task Reason_is_passed_on_as_sent_the_handler_trims_it()
    {
        var id = Guid.NewGuid();

        using var response = await _client.SendAsync(Cancel(id, """{"reason":"  Wrong size \t"}"""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(new CancelOrderCommand(id, "  Wrong size \t"), factory.DispatchedCommands);
    }

    [Fact]
    public async Task No_Idempotency_Key_is_needed()
    {
        var id = Guid.NewGuid();
        using var request = Cancel(id, "{}");
        Assert.False(request.Headers.Contains("Idempotency-Key"));

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"reason":""")]
    [InlineData("""{"reason":42}""")]
    [InlineData("not json")]
    public async Task Unreadable_body_is_a_400_and_never_dispatched(string json)
    {
        var id = Guid.NewGuid();

        using var response = await _client.SendAsync(Cancel(id, json));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationType);
        Assert.Equal(0, CancelsFor(id));
    }

    [Fact]
    public async Task Body_larger_than_16_KB_is_413_and_never_dispatched()
    {
        var id = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new { reason = new string('x', 17 * 1024) });

        using var response = await _client.SendAsync(Cancel(id, json));

        await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, PayloadTooLargeType);
        Assert.Equal(0, CancelsFor(id));
    }

    [Fact]
    public async Task Chunked_body_larger_than_16_KB_is_413_as_well()
    {
        // No Content-Length: the limit must hold while the body is read, not only for the declared length.
        var id = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new { reason = new string('x', 17 * 1024) });
        using var request = new HttpRequestMessage(HttpMethod.Post, CancelPath(id))
        {
            Content = new StreamContent(new NonSeekableStream(Encoding.UTF8.GetBytes(json)))
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.TransferEncodingChunked = true;

        using var response = await _client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, PayloadTooLargeType);
        Assert.Equal(0, CancelsFor(id));
    }

    [Fact]
    public async Task Longest_valid_reason_fully_escaped_fits_under_the_cap()
    {
        // R11: 500 characters that JSON escapes as \uXXXX are about 3 KB, far below 16 KB.
        var id = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new { reason = new string('<', 500) });
        Assert.InRange(Encoding.UTF8.GetByteCount(json), 3_000, 16 * 1024);

        using var response = await _client.SendAsync(Cancel(id, json));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("3f1c2b9e6a1d4c399f1e2d7a5b8c0e11")]   // a Guid for .NET, but not the uuid format of the contract
    public async Task Malformed_id_is_a_400_on_id_in_Persian_and_is_never_dispatched(string id)
    {
        var before = factory.DispatchedCommands.OfType<CancelOrderCommand>().Count();

        using var response = await _client.PostAsync($"/api/orders/{id}/cancel", null);

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationType);
        var error = Assert.Single(problem.GetProperty("errors").EnumerateObject());
        Assert.Equal("id", error.Name);
        Assert.Equal("شناسه سفارش باید یک UUID معتبر باشد.", Assert.Single(error.Value.EnumerateArray()).GetString());
        Assert.Equal(before, factory.DispatchedCommands.OfType<CancelOrderCommand>().Count());
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {(int)status}, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonDocument.Parse(text).RootElement;
        Assert.Equal(type, problem.GetProperty("type").GetString());
        return problem;
    }
}
