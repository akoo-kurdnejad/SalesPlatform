using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// The generated OpenAPI document carries the parts of the contracts that callers rely on: the operations, their internal
/// marker (spec 001 FR-014, spec 002 FR-020), parameters, headers and response codes.
/// Contracts: spec 001 contracts/place-order.openapi.yaml, spec 002 contracts/orders.openapi.yaml.
/// </summary>
public class OpenApiDocumentTests(OpenApiDocumentTests.DevelopmentFactory factory) : IClassFixture<OpenApiDocumentTests.DevelopmentFactory>
{
    private const string ETagPattern = "^\"[1-9][0-9]{0,18}\"$";

    private static Task<JsonElement> PlaceOrderOperationAsync(HttpClient client) => OperationAsync(client, "/api/orders", "post");

    private static async Task<JsonElement> OperationAsync(HttpClient client, string path, string method)
    {
        using var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();

        var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return document.GetProperty("paths").GetProperty(path).GetProperty(method);
    }

    [Fact]
    public async Task PlaceOrder_operation_is_marked_internal()
    {
        var operation = await PlaceOrderOperationAsync(factory.CreateClient());

        Assert.Equal("PlaceOrder", operation.GetProperty("operationId").GetString());
        Assert.True(operation.GetProperty("x-internal").GetBoolean());
        Assert.Contains("داخلی", operation.GetProperty("description").GetString());
    }

    [Fact]
    public async Task Idempotency_key_header_is_required_and_constrained()
    {
        var operation = await PlaceOrderOperationAsync(factory.CreateClient());

        var header = Assert.Single(
            operation.GetProperty("parameters").EnumerateArray(),
            p => p.GetProperty("name").GetString() == "Idempotency-Key");
        Assert.Equal("header", header.GetProperty("in").GetString());
        Assert.True(header.GetProperty("required").GetBoolean());

        var schema = header.GetProperty("schema");
        Assert.Equal(64, schema.GetProperty("maxLength").GetInt32());
        Assert.Equal("^[A-Za-z0-9_-]{1,64}$", schema.GetProperty("pattern").GetString());
    }

    [Fact]
    public async Task Documented_responses_include_success_and_every_error_category()
    {
        var operation = await PlaceOrderOperationAsync(factory.CreateClient());

        var codes = operation.GetProperty("responses").EnumerateObject().Select(r => r.Name).ToList();
        Assert.All(new[] { "201", "400", "413", "422", "500" }, code => Assert.Contains(code, codes));
    }

    [Fact]
    public async Task GetOrderById_is_internal_and_documents_its_id_ETag_and_responses()
    {
        var operation = await OperationAsync(factory.CreateClient(), "/api/orders/{id}", "get");

        AssertInternal(operation, "GetOrderById");
        AssertOrderId(operation);
        AssertETag(operation);
        AssertResponses(operation, "200", "400", "404", "500");
    }

    [Fact]
    public async Task CancelOrder_is_internal_with_an_optional_body_an_ETag_and_its_responses()
    {
        var operation = await OperationAsync(factory.CreateClient(), "/api/orders/{id}/cancel", "post");

        AssertInternal(operation, "CancelOrder");
        AssertOrderId(operation);
        var body = operation.GetProperty("requestBody");
        Assert.False(body.TryGetProperty("required", out var required) && required.GetBoolean());
        Assert.True(body.GetProperty("content").TryGetProperty("application/json", out _));
        AssertETag(operation);
        AssertIfMatch(operation);
        AssertResponses(operation, "200", "400", "404", "409", "412", "413", "422", "500");
    }

    [Fact]
    public async Task ConfirmOrder_is_internal_without_a_body_with_an_ETag_and_its_responses()
    {
        var operation = await OperationAsync(factory.CreateClient(), "/api/orders/{id}/confirm", "post");

        AssertInternal(operation, "ConfirmOrder");
        AssertOrderId(operation);
        Assert.False(operation.TryGetProperty("requestBody", out _));
        AssertETag(operation);
        AssertIfMatch(operation);
        AssertResponses(operation, "200", "400", "404", "409", "412", "422", "500");
    }

    [Fact]
    public async Task GetOrderById_has_no_If_Match_header()
    {
        var operation = await OperationAsync(factory.CreateClient(), "/api/orders/{id}", "get");

        Assert.DoesNotContain(operation.GetProperty("parameters").EnumerateArray(), p => p.GetProperty("name").GetString() == "If-Match");
    }

    [Fact]
    public async Task GetCustomerOrders_is_internal_warns_about_customerId_and_documents_its_paging_and_responses()
    {
        var operation = await OperationAsync(factory.CreateClient(), "/api/orders", "get");

        AssertInternal(operation, "GetCustomerOrders");
        var description = operation.GetProperty("description").GetString();
        Assert.Contains("customerId", description);
        Assert.Contains("ناامن", description);
        Assert.Contains("فاز 5", description);

        var customerId = QueryParameter(operation, "customerId");
        Assert.True(customerId.GetProperty("required").GetBoolean());
        Assert.Equal("string", customerId.GetProperty("schema").GetProperty("type").GetString());
        Assert.Equal("uuid", customerId.GetProperty("schema").GetProperty("format").GetString());

        var page = QueryParameter(operation, "page");
        AssertOptional(page);
        AssertInteger(page.GetProperty("schema"), minimum: 1, maximum: null, @default: 1);

        var pageSize = QueryParameter(operation, "pageSize");
        AssertOptional(pageSize);
        AssertInteger(pageSize.GetProperty("schema"), minimum: 1, maximum: 100, @default: 20);

        AssertResponses(operation, "200", "400", "500");
    }

    private static JsonElement QueryParameter(JsonElement operation, string name)
    {
        var parameter = Assert.Single(operation.GetProperty("parameters").EnumerateArray(), p => p.GetProperty("name").GetString() == name);
        Assert.Equal("query", parameter.GetProperty("in").GetString());
        return parameter;
    }

    private static void AssertOptional(JsonElement parameter) =>
        Assert.False(parameter.TryGetProperty("required", out var required) && required.GetBoolean());

    /// <summary>Bound as a string (a malformed number is a 400 under its name), but documented as the contract's int32.</summary>
    private static void AssertInteger(JsonElement schema, int minimum, int? maximum, int @default)
    {
        Assert.Equal("integer", schema.GetProperty("type").GetString());
        Assert.Equal("int32", schema.GetProperty("format").GetString());
        Assert.Equal(minimum, schema.GetProperty("minimum").GetInt32());
        if (maximum is null)
            Assert.False(schema.TryGetProperty("maximum", out _));
        else
            Assert.Equal(maximum, schema.GetProperty("maximum").GetInt32());
        Assert.Equal(@default, schema.GetProperty("default").GetInt32());
    }

    [Fact]
    public async Task Order_details_always_carry_a_nullable_closure_reason_and_the_list_does_not()
    {
        // ADR-0011 Amendment 4: the field is always written (null without a reason), so it is required but nullable.
        using var response = await factory.CreateClient().GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var schemas = document.GetProperty("components").GetProperty("schemas");

        var details = schemas.GetProperty("OrderDetailsResponse");
        Assert.Contains("closureReason", details.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
        var reason = details.GetProperty("properties").GetProperty("closureReason");
        Assert.Equal(["null", "string"], reason.GetProperty("type").EnumerateArray().Select(t => t.GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(500, reason.GetProperty("maxLength").GetInt32());

        Assert.False(schemas.GetProperty("OrderSummaryResponse").GetProperty("properties").TryGetProperty("closureReason", out _));
    }

    /// <summary>FR-020: marked internal, and the description says that there is no authentication.</summary>
    private static void AssertInternal(JsonElement operation, string operationId)
    {
        Assert.Equal(operationId, operation.GetProperty("operationId").GetString());
        Assert.True(operation.GetProperty("x-internal").GetBoolean());
        var description = operation.GetProperty("description").GetString();
        Assert.Contains("داخلی", description);
        Assert.Contains("بدون احراز هویت", description);
    }

    /// <summary>Bound as a string (a malformed id is a 400, not a 404), but documented as a uuid.</summary>
    private static void AssertOrderId(JsonElement operation)
    {
        var id = Assert.Single(operation.GetProperty("parameters").EnumerateArray(), p => p.GetProperty("name").GetString() == "id");
        Assert.Equal("path", id.GetProperty("in").GetString());
        Assert.True(id.GetProperty("required").GetBoolean());
        Assert.Equal("string", id.GetProperty("schema").GetProperty("type").GetString());
        Assert.Equal("uuid", id.GetProperty("schema").GetProperty("format").GetString());
    }

    private static void AssertETag(JsonElement operation)
    {
        var header = operation.GetProperty("responses").GetProperty("200").GetProperty("headers").GetProperty("ETag");
        Assert.True(header.GetProperty("required").GetBoolean());
        Assert.Equal(ETagPattern, header.GetProperty("schema").GetProperty("pattern").GetString());
    }

    /// <summary>US5, FR-017: an optional request header in the same strong-tag format as the ETag (contracts IfMatch).</summary>
    private static void AssertIfMatch(JsonElement operation)
    {
        var header = Assert.Single(
            operation.GetProperty("parameters").EnumerateArray(),
            p => p.GetProperty("name").GetString() == "If-Match");
        Assert.Equal("header", header.GetProperty("in").GetString());
        AssertOptional(header);
        Assert.Equal("string", header.GetProperty("schema").GetProperty("type").GetString());
        Assert.Equal(ETagPattern, header.GetProperty("schema").GetProperty("pattern").GetString());
        Assert.False(string.IsNullOrWhiteSpace(header.GetProperty("description").GetString()));
    }

    private static void AssertResponses(JsonElement operation, params string[] codes) =>
        Assert.Equal(codes, operation.GetProperty("responses").EnumerateObject().Select(r => r.Name).Order(StringComparer.Ordinal));

    /// <summary>The OpenAPI document is mapped in Development only; no database is touched.</summary>
    public sealed class DevelopmentFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("DatabaseOptions:ApplyMigrationsOnStartup", "false");
        }
    }
}
