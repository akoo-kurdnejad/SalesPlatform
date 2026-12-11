using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// The generated OpenAPI document carries the parts of contracts/place-order.openapi.yaml that callers rely on:
/// the operation, its internal marker (FR-014), the required Idempotency-Key header and the response codes.
/// </summary>
public class OpenApiDocumentTests(OpenApiDocumentTests.DevelopmentFactory factory) : IClassFixture<OpenApiDocumentTests.DevelopmentFactory>
{
    private static async Task<JsonElement> PlaceOrderOperationAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();

        var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return document.GetProperty("paths").GetProperty("/api/orders").GetProperty("post");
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
