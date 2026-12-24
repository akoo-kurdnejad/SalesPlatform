using System.Net;
using System.Text.Json;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.ValueObjects;
using Ordering.IntegrationTests.Infrastructure;
using Ordering.IntegrationTests.PlaceOrderApi;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>US1: one stored order over real HTTP, read through the read rows.</summary>
public class GetOrderTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Every_field_comes_from_its_own_column()
    {
        // A different value in every field: two swapped columns of the same type show up only here.
        OrderItemInput[] items =
        [
            new(ProductId.New(), ProductVariantId.New(), "Keyboard", "kb-01", Money.Create(1250.50m, "IRR"), Quantity.Create(2)),
            new(ProductId.New(), ProductVariantId.New(), "Mouse", "ms-07", Money.Create(99.99m, "IRR"), Quantity.Create(3))
        ];
        var createdAt = new DateTimeOffset(2026, 12, 1, 10, 20, 30, TimeSpan.Zero);
        var order = Order.Create(
            CustomerId.New(),
            Address.Create("Iran", "Fars", "Shiraz", "Zand Blvd.", "7134567890"),
            Address.Create("Turkey", "Marmara", "Istanbul", "Istiklal Cd.", "34430"),
            items,
            createdAt);
        var id = await StoreAsync(Factory, order);

        using var response = await GetOrderAsync(Factory.CreateClient(), $"{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["\"1\""], response.Headers.GetValues("ETag"));
        var body = await JsonAsync(response);
        Assert.Equal(id, body.GetProperty("orderId").GetGuid());
        Assert.Equal(order.CustomerId.Value, body.GetProperty("customerId").GetGuid());
        Assert.Equal("Pending", body.GetProperty("status").GetString());
        Assert.Equal(createdAt, body.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(2800.97m, body.GetProperty("totalAmount").GetDecimal());
        Assert.Equal("IRR", body.GetProperty("currency").GetString());
        Assert.Equal(["Iran", "Fars", "Shiraz", "Zand Blvd.", "7134567890"], AddressFields(body, "shippingAddress"));
        Assert.Equal(["Turkey", "Marmara", "Istanbul", "Istiklal Cd.", "34430"], AddressFields(body, "billingAddress"));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("closureReason").ValueKind);   // always written, null without a reason

        // Items come in the order of their ids; PostgreSQL compares a uuid like its text form.
        var expectedItems = order.Items.OrderBy(i => i.Id.Value.ToString(), StringComparer.Ordinal).ToList();
        var actualItems = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(expectedItems.Count, actualItems.Count);
        foreach (var (expected, actual) in expectedItems.Zip(actualItems))
        {
            Assert.Equal(expected.ProductId.Value, actual.GetProperty("productId").GetGuid());
            Assert.Equal(expected.ProductVariantId.Value, actual.GetProperty("productVariantId").GetGuid());
            Assert.Equal(expected.ProductName, actual.GetProperty("productName").GetString());
            Assert.Equal(expected.UnitPrice.Amount, actual.GetProperty("unitPrice").GetDecimal());
            Assert.Equal("IRR", actual.GetProperty("currency").GetString());
            Assert.Equal(expected.Quantity.Value, actual.GetProperty("quantity").GetInt32());
            Assert.Equal(expected.TotalPrice.Amount, actual.GetProperty("lineTotal").GetDecimal());
        }

        Assert.Equal(
            body.GetProperty("totalAmount").GetDecimal(),
            actualItems.Sum(i => i.GetProperty("lineTotal").GetDecimal()));
    }

    [Fact]
    public async Task Reason_of_a_cancel_over_HTTP_is_returned_with_the_order()
    {
        var id = await StoreAsync(Factory, NewOrder());
        var client = Factory.CreateClient();
        using var cancelled = await CancelAsync(client, $"{id}", """{"reason":"  Customer changed their mind. "}""");
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        using var response = await GetOrderAsync(client, $"{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal("Cancelled", body.GetProperty("status").GetString());
        Assert.Equal("Customer changed their mind.", body.GetProperty("closureReason").GetString());
    }

    [Fact]
    public async Task Reason_of_a_reject_is_stored_and_returned_with_the_order()
    {
        // Reject has no endpoint yet (the saga will call it, phase 4): through the domain and the real write model.
        var order = NewOrder();
        order.Reject(" Out of stock ");
        var id = await StoreAsync(Factory, order);

        using var response = await GetOrderAsync(Factory.CreateClient(), $"{id}");

        var body = await JsonAsync(response);
        Assert.Equal("Rejected", body.GetProperty("status").GetString());
        Assert.Equal("Out of stock", body.GetProperty("closureReason").GetString());
    }

    private static string[] AddressFields(JsonElement body, string name)
    {
        var address = body.GetProperty(name);
        return [.. new[] { "country", "province", "city", "street", "postalCode" }.Select(f => address.GetProperty(f).GetString()!)];
    }

    [Fact]
    public async Task Location_of_a_placed_order_returns_that_order_and_a_missing_province_is_empty()
    {
        var client = Factory.CreateClient();
        var customerId = Guid.NewGuid();
        var request = PlaceOrderRequests.Valid(customerId);
        request["shippingAddress"]!["province"] = null;
        using var placed = await PlaceOrderRequests.PostAsync(client, "us1-location", request);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);

        using var response = await client.GetAsync(placed.Headers.Location);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal(await PlaceOrderRequests.OrderIdAsync(placed), body.GetProperty("orderId").GetGuid());
        Assert.Equal(customerId, body.GetProperty("customerId").GetGuid());
        Assert.Equal(string.Empty, body.GetProperty("shippingAddress").GetProperty("province").GetString());
        Assert.Equal(string.Empty, body.GetProperty("billingAddress").GetProperty("province").GetString());
    }

    [Fact]
    public async Task Unknown_id_is_404_not_found_with_a_traceId()
    {
        await StoreAsync(Factory, NewOrder());   // another order exists

        using var response = await GetOrderAsync(Factory.CreateClient(), $"{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "urn:salesplatform:problem:not-found");
    }

    [Theory]
    [InlineData("not-a-uuid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]   // well-formed, refused by the validator
    public async Task Malformed_or_empty_id_is_400_on_id(string id)
    {
        using var response = await GetOrderAsync(Factory.CreateClient(), id);

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "urn:salesplatform:problem:validation");
        Assert.Equal("id", Assert.Single(problem.GetProperty("errors").EnumerateObject()).Name);
    }

    public static TheoryData<OrderStatus> AllStatuses => [.. Enum.GetValues<OrderStatus>()];

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public async Task Order_is_readable_in_every_stored_status(OrderStatus status)
    {
        var id = await StoreAsync(Factory, NewOrder());
        await SetStatusAsync(Factory, id, status);

        using var response = await GetOrderAsync(Factory.CreateClient(), $"{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(status.ToString(), (await JsonAsync(response)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Details_are_read_with_one_SQL_command()
    {
        // Two commands could see two versions of the order, and the ETag would not belong to the body (R4).
        var id = await StoreAsync(Factory, NewOrder(items: [Item(), Item()]));
        var capture = new CapturingCommandInterceptor();
        await using var host = Factory.WithTestHooks(interceptors: capture);

        using var response = await GetOrderAsync(host.CreateClient(), $"{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, (await JsonAsync(response)).GetProperty("items").GetArrayLength());
        var sql = Assert.Single(capture.Commands);
        Assert.Contains("\"Version\"", sql);
        Assert.Contains("\"OrderItems\"", sql);
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await JsonAsync(response);
        Assert.Equal(type, problem.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        return problem;
    }
}
