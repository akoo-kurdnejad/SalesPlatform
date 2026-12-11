using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ordering.IntegrationTests.Idempotency;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>
/// Request bodies for POST /api/orders as JSON (the wire format, not the C# command), plus the HTTP helpers.
/// Every call returns a new document, so a test can change any field.
/// </summary>
internal static class PlaceOrderRequests
{
    public const string Path = "/api/orders";
    public const string KeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";

    public static JsonObject Address() => new()
    {
        ["country"] = "Iran",
        ["province"] = "Tehran",
        ["city"] = "Tehran",
        ["street"] = "Valiasr St.",
        ["postalCode"] = "1234567890"
    };

    public static JsonObject Item(decimal unitPrice = 100m, int quantity = 1, string currency = "IRR", Guid? productId = null) => new()
    {
        ["productId"] = productId ?? Guid.NewGuid(),
        ["productVariantId"] = Guid.NewGuid(),
        ["productName"] = "Keyboard",
        ["sku"] = "kb-01",
        ["unitPriceAmount"] = unitPrice,
        ["currency"] = currency,
        ["quantity"] = quantity
    };

    /// <summary>One item, no billing address.</summary>
    public static JsonObject Valid(Guid? customerId = null) => WithItems(customerId, Item());

    public static JsonObject WithItems(Guid? customerId, params JsonObject[] items) => new()
    {
        ["customerId"] = customerId ?? Guid.NewGuid(),
        ["shippingAddress"] = Address(),
        ["billingAddress"] = null,
        ["items"] = new JsonArray(items.Cast<JsonNode?>().ToArray())
    };

    public static HttpRequestMessage Post(string? key, JsonNode body) => PostRaw(key, body.ToJsonString());

    public static HttpRequestMessage PostRaw(string? key, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (key is not null)
            request.Headers.Add(KeyHeader, key);
        return request;
    }

    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string? key, JsonNode body)
    {
        using var request = Post(key, body);
        return await client.SendAsync(request);
    }

    public static async Task<Guid> OrderIdAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("orderId").GetGuid();
    }

    public static bool WasReplayed(HttpResponseMessage response) =>
        response.Headers.TryGetValues(ReplayedHeader, out var values) && values.SingleOrDefault() == "true";

    /// <summary>Orders, outbox messages and idempotency records, counted in a fresh scope.</summary>
    public static Task<RowCounts> CountRowsAsync(OrderingApiFactory factory) => IdempotencyTestData.CountRowsAsync(factory);
}
