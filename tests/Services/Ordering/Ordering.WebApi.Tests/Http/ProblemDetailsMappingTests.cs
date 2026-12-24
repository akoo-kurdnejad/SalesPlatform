using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// ADR-0017 through the real pipeline: every exception that leaves the command bus becomes
/// <c>application/problem+json</c> with a fixed <c>type</c>, a <c>title</c> and a <c>traceId</c>
/// (contracts/problem-types.md). The URNs are written out here on purpose: they are the contract, not the constants.
/// </summary>
public class ProblemDetailsMappingTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    private const string ValidationType = "urn:salesplatform:problem:validation";
    private const string BusinessRuleType = "urn:salesplatform:problem:business-rule";
    private const string KeyReusedType = "urn:salesplatform:problem:idempotency-key-reused";
    private const string ConcurrencyType = "urn:salesplatform:problem:concurrency-conflict";
    private const string NotFoundType = "urn:salesplatform:problem:not-found";
    private const string PreconditionFailedType = "urn:salesplatform:problem:precondition-failed";
    private const string InternalErrorType = "urn:salesplatform:problem:internal-error";
    private const string PayloadTooLargeType = "urn:salesplatform:problem:payload-too-large";

    private readonly HttpClient _client = factory.CreateClient();

    // ---- success path of the endpoint --------------------------------------------------------------------------

    [Fact]
    public async Task Valid_request_is_dispatched_as_a_command_and_answered_with_201_and_location()
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post("endpoint-ok"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/orders/{ApiTestFactory.PlacedOrderId}", response.Headers.Location?.OriginalString);
        Assert.False(response.Headers.Contains("Idempotent-Replayed"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ApiTestFactory.PlacedOrderId, body.RootElement.GetProperty("orderId").GetGuid());

        var command = Assert.Single(factory.DispatchedCommands.OfType<PlaceOrderCommand>(), c => c.IdempotencyKey == "endpoint-ok");
        Assert.Equal(Guid.Parse("7d1f3a52-2c4e-4b8a-9d36-0f5e1c2b3a4d"), command.CustomerId);
        Assert.Equal("Tehran", command.ShippingAddress.City);
        Assert.Null(command.BillingAddress);
        var item = Assert.Single(command.Items);
        Assert.Equal(1250.50m, item.UnitPriceAmount);
        Assert.Equal(2, item.Quantity);
    }

    [Fact]
    public async Task Replayed_request_gets_the_same_201_plus_the_replay_header()
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post("replay"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(["true"], response.Headers.GetValues("Idempotent-Replayed"));
    }

    [Fact]
    public async Task Missing_key_reaches_the_validator_as_an_empty_key()
    {
        // The header is optional for model binding, so the validator (not the framework) reports it, on the header name.
        using var response = await _client.SendAsync(PlaceOrderRequests.Post(idempotencyKey: null));

        Assert.Contains(factory.DispatchedCommands.OfType<PlaceOrderCommand>(), c => c.IdempotencyKey == string.Empty);
    }

    // ---- exception → problem details ----------------------------------------------------------------------------

    [Fact]
    public async Task ValidationException_is_400_with_camelCase_field_paths_and_the_header_name_unchanged()
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post("validation"));
        using var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationType);

        var errors = problem.RootElement.GetProperty("errors");
        Assert.Equal(
            ["Idempotency-Key", "items[1].quantity", "shippingAddress.city"],
            errors.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("تعداد باید بزرگ‌تر از صفر باشد.", errors.GetProperty("items[1].quantity")[0].GetString());
    }

    [Fact]
    public async Task Unreadable_body_is_400_validation_without_parser_details()
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.PostRaw("malformed", "{ \"customerId\": "));
        using var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationType);

        Assert.False(problem.RootElement.TryGetProperty("detail", out _));
        var raw = problem.RootElement.GetRawText();
        Assert.DoesNotContain("Json", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", raw, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("business-rule", "Order items must share one currency.")]
    [InlineData("domain", "Order cannot contain the same product variant more than once.")]
    public async Task Domain_exceptions_are_422_business_rule_with_the_message_as_detail(string key, string message)
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post(key));
        using var problem = await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, BusinessRuleType);

        Assert.Equal(message, problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Reused_key_is_422_with_its_own_type()
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post("reused"));
        using var problem = await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, KeyReusedType);

        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("detail").GetString()));
    }

    [Fact]
    public async Task Concurrency_conflict_is_409()
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post("concurrency"));
        using var _ = await AssertProblemAsync(response, HttpStatusCode.Conflict, ConcurrencyType);
    }

    [Theory]
    [InlineData("not-found", HttpStatusCode.NotFound, NotFoundType)]
    [InlineData("version-mismatch", HttpStatusCode.PreconditionFailed, PreconditionFailedType)]
    public async Task Missing_order_and_version_mismatch_have_their_own_type_and_reveal_no_order_data(
        string key, HttpStatusCode status, string type)
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post(key));
        using var problem = await AssertProblemAsync(response, status, type);

        Assert.False(problem.RootElement.TryGetProperty("detail", out _));
        Assert.False(problem.RootElement.TryGetProperty("errors", out _));
        var raw = problem.RootElement.GetRawText();
        Assert.DoesNotContain(ApiTestFactory.FailedOrderId.ToString(), raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"{ApiTestFactory.ExpectedVersion}", raw, StringComparison.Ordinal);
        Assert.DoesNotContain($"{ApiTestFactory.ActualVersion}", raw, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unsupported")]   // ADR-0011 Amendment 2: a data/program error, not the caller's
    [InlineData("unexpected")]
    public async Task Other_exceptions_are_500_without_internal_details_and_are_logged_with_the_traceId(string key)
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post(key));
        using var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError, InternalErrorType);

        Assert.False(problem.RootElement.TryGetProperty("detail", out _));
        var raw = problem.RootElement.GetRawText();
        foreach (var leak in new[] { "Exception", "Npgsql", "Orders", "secret", "StockReserved", " at " })
            Assert.DoesNotContain(leak, raw, StringComparison.Ordinal);

        var traceId = problem.RootElement.GetProperty("traceId").GetString()!;
        Assert.Contains(factory.Logs.Entries, e =>
            e.Level == LogLevel.Error && e.Exception is not null && e.Message.Contains(traceId, StringComparison.Ordinal));
    }

    // ---- request body size cap (ADR-0017 Amendment 1) ------------------------------------------------------------

    [Fact]
    public async Task Body_larger_than_256_KB_is_413_and_never_dispatched()
    {
        var body = PlaceOrderRequests.Body(productName: new string('x', 300 * 1024));

        using var response = await _client.SendAsync(PlaceOrderRequests.Post("too-large", body));
        using var problem = await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, PayloadTooLargeType);

        Assert.False(problem.RootElement.TryGetProperty("detail", out _));
        Assert.DoesNotContain(factory.DispatchedCommands.OfType<PlaceOrderCommand>(), c => c.IdempotencyKey == "too-large");
    }

    [Fact]
    public async Task Chunked_body_larger_than_256_KB_is_413_as_well()
    {
        // No Content-Length: the limit must hold while the body is read, not only for the declared length.
        var json = JsonSerializer.Serialize(PlaceOrderRequests.Body(productName: new string('x', 300 * 1024)));
        using var request = new HttpRequestMessage(HttpMethod.Post, PlaceOrderRequests.Path)
        {
            Content = new StreamContent(new NonSeekableStream(System.Text.Encoding.UTF8.GetBytes(json)))
        };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        request.Headers.TransferEncodingChunked = true;
        request.Headers.Add("Idempotency-Key", "too-large-chunked");

        using var response = await _client.SendAsync(request);
        using var _ = await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, PayloadTooLargeType);
        Assert.DoesNotContain(factory.DispatchedCommands.OfType<PlaceOrderCommand>(), c => c.IdempotencyKey == "too-large-chunked");
    }

    [Fact]
    public async Task Largest_valid_order_fits_comfortably_under_the_cap()
    {
        // 50 items (FR-017) with 200-character names (the column limit) must not be refused for size.
        var body = PlaceOrderRequests.Body(itemCount: PlaceOrderCommandValidator.MaxItems, productName: new string('n', 200));

        using var response = await _client.SendAsync(PlaceOrderRequests.Post("largest-valid", body));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    // ---- framework responses ------------------------------------------------------------------------------------

    [Fact]
    public async Task Unknown_route_is_a_404_problem_with_a_traceId()
    {
        using var response = await _client.GetAsync("/api/does-not-exist");

        using var _ = await AssertProblemAsync(response, HttpStatusCode.NotFound, expectedType: null);
    }

    [Fact]
    public async Task Wrong_method_is_a_405_problem_with_a_traceId()
    {
        // DELETE: /api/orders answers GET (the customer order list) and POST, nothing else.
        using var response = await _client.DeleteAsync(PlaceOrderRequests.Path);

        using var _ = await AssertProblemAsync(response, HttpStatusCode.MethodNotAllowed, expectedType: null);
    }

    /// <summary>Common shape of every error: problem+json, status, type (when ours), title and traceId.</summary>
    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string? expectedType)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {(int)status}, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = JsonDocument.Parse(text);
        var root = problem.RootElement;
        Assert.Equal((int)status, root.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
        if (expectedType is not null)
            Assert.Equal(expectedType, root.GetProperty("type").GetString());
        return problem;
    }

    /// <summary>A stream without a length, so HttpClient cannot send a Content-Length.</summary>
    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();
    }
}
