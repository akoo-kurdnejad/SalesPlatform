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
