using System.Net;
using System.Text.Json;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Enums;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>
/// US4 over real HTTP: a confirm changes the order and writes exactly one event; every failure leaves the order, its version
/// and the outbox exactly as they were.
/// </summary>
public class ConfirmOrderTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string BusinessRuleType = "urn:salesplatform:problem:business-rule";
    private const string NotFoundType = "urn:salesplatform:problem:not-found";
    private const string InternalErrorType = "urn:salesplatform:problem:internal-error";

    private static List<OutboxMessage> Events<TEvent>(OrderSnapshot snapshot) =>
        [.. snapshot.Outbox.Where(m => m.EventType == typeof(TEvent).FullName)];

    /// <summary>A 200 with the contract body; returns the version from the ETag.</summary>
    private static async Task<long> AssertInStatusAsync(HttpResponseMessage response, Guid id, string status)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)response.StatusCode}: {text}");
        var body = JsonDocument.Parse(text).RootElement;
        Assert.Equal(id, body.GetProperty("orderId").GetGuid());
        Assert.Equal(status, body.GetProperty("status").GetString());
        var etag = Assert.Single(response.Headers.GetValues("ETag"));
        return long.Parse(etag.Trim('"'), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {(int)status}, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonDocument.Parse(text).RootElement;
        Assert.Equal(type, problem.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        return problem;
    }

    [Fact]
    public async Task Pending_order_is_confirmed_with_one_event()
    {
        var id = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, id);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}");

        var etagVersion = await AssertInStatusAsync(response, id, "Confirmed");
        var after = await SnapshotAsync(Factory, id);
        Assert.Equal(OrderStatus.Confirmed, after.Status);
        Assert.Equal(before.Version + 1, after.Version);
        Assert.Equal(after.Version, etagVersion);   // the result is read after the commit
        Assert.Equal(before.Outbox.Count + 1, after.Outbox.Count);
        Assert.Single(Events<OrderConfirmedDomainEvent>(after));
    }

    [Fact]
    public async Task Repeated_confirm_is_a_no_op_with_the_same_version_and_no_second_event()
    {
        var id = await StoreAsync(Factory, NewOrder());
        var client = Factory.CreateClient();
        using var first = await ConfirmAsync(client, $"{id}");
        var firstVersion = await AssertInStatusAsync(first, id, "Confirmed");
        var before = await SnapshotAsync(Factory, id);

        using var second = await ConfirmAsync(client, $"{id}");

        Assert.Equal(firstVersion, await AssertInStatusAsync(second, id, "Confirmed"));
        await AssertUnchangedAsync(Factory, id, before);
        Assert.Single(Events<OrderConfirmedDomainEvent>(before));
    }

    [Fact]
    public async Task Confirmed_order_can_then_be_cancelled_without_a_reason()
    {
        // Story 3, scenario 2, from the outside: both steps over HTTP.
        var id = await StoreAsync(Factory, NewOrder());
        var client = Factory.CreateClient();
        using var confirmed = await ConfirmAsync(client, $"{id}");
        var confirmedVersion = await AssertInStatusAsync(confirmed, id, "Confirmed");

        using var cancelled = await CancelAsync(client, $"{id}");

        Assert.Equal(confirmedVersion + 1, await AssertInStatusAsync(cancelled, id, "Cancelled"));
        var after = await SnapshotAsync(Factory, id);
        Assert.Equal(OrderStatus.Cancelled, after.Status);
        Assert.Single(Events<OrderConfirmedDomainEvent>(after));
        var cancel = Assert.Single(Events<OrderCancelledDomainEvent>(after));
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(cancel.Payload).RootElement.GetProperty("reason").ValueKind);
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Completed)]
    [InlineData(OrderStatus.Rejected)]
    public async Task Order_that_can_no_longer_be_confirmed_is_422_and_unchanged(OrderStatus status)
    {
        var id = await StoreAsync(Factory, NewOrder());
        await SetStatusAsync(Factory, id, status);
        var before = await SnapshotAsync(Factory, id);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}");

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, BusinessRuleType);
        await AssertUnchangedAsync(Factory, id, before);
    }

    [Theory]
    [InlineData(OrderStatus.StockReserved)]
    [InlineData(OrderStatus.AwaitingPayment)]
    [InlineData(OrderStatus.PaymentSuccess)]
    [InlineData(OrderStatus.PaymentFailed)]
    [InlineData(OrderStatus.StockFailed)]
    public async Task Order_in_a_status_without_behaviour_is_500_without_details_and_unchanged(OrderStatus status)
    {
        var id = await StoreAsync(Factory, NewOrder());
        await SetStatusAsync(Factory, id, status);
        var before = await SnapshotAsync(Factory, id);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}");

        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError, InternalErrorType);
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.DoesNotContain(status.ToString(), problem.GetRawText());
        await AssertUnchangedAsync(Factory, id, before);
    }

    [Fact]
    public async Task Unknown_order_is_404()
    {
        var other = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, other);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, NotFoundType);
        await AssertUnchangedAsync(Factory, other, before);
    }
}
