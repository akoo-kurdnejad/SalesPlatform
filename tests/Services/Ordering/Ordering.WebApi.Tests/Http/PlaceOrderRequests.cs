using System.Net.Http.Json;

namespace Ordering.WebApi.Tests.Http;

/// <summary>Raw HTTP requests for POST /api/orders, built from JSON so the wire format is what is tested.</summary>
internal static class PlaceOrderRequests
{
    public const string Path = "/api/orders";

    public static object Body(int itemCount = 1, string productName = "Keyboard") => new
    {
        customerId = "7d1f3a52-2c4e-4b8a-9d36-0f5e1c2b3a4d",
        shippingAddress = new { country = "Iran", province = "Tehran", city = "Tehran", street = "Valiasr St.", postalCode = "1234567890" },
        billingAddress = (object?)null,
        items = Enumerable.Range(0, itemCount).Select(i => new
        {
            productId = Guid.NewGuid(),
            productVariantId = Guid.NewGuid(),
            productName,
            sku = $"kb-{i:00}",
            unitPriceAmount = 1250.50m,
            currency = "IRR",
            quantity = 2
        }).ToArray()
    };

    public static HttpRequestMessage Post(string? idempotencyKey, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(body ?? Body()) };
        if (idempotencyKey is not null)
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        return request;
    }

    public static HttpRequestMessage PostRaw(string idempotencyKey, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return request;
    }
}
