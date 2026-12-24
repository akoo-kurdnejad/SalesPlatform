using System.Net;
using System.Text.Json;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.IntegrationTests.Infrastructure;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>
/// US3 over real HTTP: a cancel changes the order and writes exactly one event in the same transaction; every failure leaves
/// the order, its version and the outbox exactly as they were (FR-014).
/// </summary>
public class CancelOrderTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string BusinessRuleType = "urn:salesplatform:problem:business-rule";
    private const string NotFoundType = "urn:salesplatform:problem:not-found";
    private const string ValidationType = "urn:salesplatform:problem:validation";
    private const string InternalErrorType = "urn:salesplatform:problem:internal-error";
    private const string PayloadTooLargeType = "urn:salesplatform:problem:payload-too-large";

    private static string? Reason(OutboxMessage cancelled) =>
        JsonDocument.Parse(cancelled.Payload).RootElement.GetProperty("reason").GetString();

    private static List<OutboxMessage> CancelEvents(OrderSnapshot snapshot) =>
        [.. snapshot.Outbox.Where(m => m.EventType == typeof(OrderCancelledDomainEvent).FullName)];

    private async Task<Guid> StoreConfirmedAsync()
    {
        var order = NewOrder();
        order.Confirm();   // from the domain, so this story does not depend on the confirm endpoint (US4)
        return await StoreAsync(Factory, order);
    }

    /// <summary>A 200 with the contract body; returns the version from the ETag.</summary>
    private static async Task<long> AssertCancelledAsync(HttpResponseMessage response, Guid id)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)response.StatusCode}: {text}");
        var body = JsonDocument.Parse(text).RootElement;
        Assert.Equal(id, body.GetProperty("orderId").GetGuid());
        Assert.Equal("Cancelled", body.GetProperty("status").GetString());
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

    // ---- success (FR-013) ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pending_order_with_a_reason_is_cancelled_with_one_event_carrying_the_reason()
    {
        var id = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, id);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", """{"reason":"Customer changed their mind."}""");

        var etagVersion = await AssertCancelledAsync(response, id);
        var after = await SnapshotAsync(Factory, id);
        Assert.Equal(OrderStatus.Cancelled, after.Status);
        Assert.Equal(before.Version + 1, after.Version);
        Assert.Equal(after.Version, etagVersion);   // the result is read after the commit
        Assert.Equal(before.Outbox.Count + 1, after.Outbox.Count);
        Assert.Equal("Customer changed their mind.", Reason(Assert.Single(CancelEvents(after))));
        Assert.Equal("Customer changed their mind.", after.ClosureReason);   // on the order too (ADR-0011 Amendment 4)
    }

    [Fact]
    public async Task Confirmed_order_without_a_body_is_cancelled_with_one_event_without_a_reason()
    {
        var id = await StoreConfirmedAsync();
        var before = await SnapshotAsync(Factory, id);
        Assert.Equal(OrderStatus.Confirmed, before.Status);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}");

        Assert.Equal(before.Version + 1, await AssertCancelledAsync(response, id));
        var after = await SnapshotAsync(Factory, id);
        Assert.Equal(OrderStatus.Cancelled, after.Status);
        Assert.Equal(before.Outbox.Count + 1, after.Outbox.Count);
        Assert.Null(Reason(Assert.Single(CancelEvents(after))));
        Assert.Null(after.ClosureReason);
    }

    [Theory]
    [InlineData("""{"reason":""}""", null)]
    [InlineData("""{"reason":"   \t "}""", null)]
    [InlineData("""{"reason":"  Wrong size \n"}""", "Wrong size")]
    public async Task Reason_is_trimmed_and_a_blank_one_means_no_reason(string json, string? stored)
    {
        var id = await StoreAsync(Factory, NewOrder());

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", json);

        await AssertCancelledAsync(response, id);
        var after = await SnapshotAsync(Factory, id);
        Assert.Equal(stored, Reason(Assert.Single(CancelEvents(after))));
        Assert.Equal(stored, after.ClosureReason);
    }

    [Fact]
    public async Task Repeated_cancel_with_another_reason_is_a_no_op_that_keeps_the_first_event()
    {
        // FR-011: same version, same single event, the first reason; the response still shows the current version.
        var id = await StoreAsync(Factory, NewOrder());
        var client = Factory.CreateClient();
        using var first = await CancelAsync(client, $"{id}", """{"reason":"first"}""");
        var firstVersion = await AssertCancelledAsync(first, id);
        var before = await SnapshotAsync(Factory, id);

        using var second = await CancelAsync(client, $"{id}", """{"reason":"second"}""");

        Assert.Equal(firstVersion, await AssertCancelledAsync(second, id));
        await AssertUnchangedAsync(Factory, id, before);
        Assert.Equal("first", Reason(Assert.Single(CancelEvents(before))));
        Assert.Equal("first", before.ClosureReason);
    }

    // ---- failures leave everything as it was (FR-014) ------------------------------------------------------------

    [Theory]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Completed)]
    [InlineData(OrderStatus.Rejected)]
    public async Task Order_that_can_no_longer_be_cancelled_is_422_and_unchanged(OrderStatus status)
    {
        var id = await StoreAsync(Factory, NewOrder());
        await SetStatusAsync(Factory, id, status);
        var before = await SnapshotAsync(Factory, id);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", """{"reason":"too late"}""");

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
        // FR-016: a status the code cannot handle yet is a server error, not a business rule.
        var id = await StoreAsync(Factory, NewOrder());
        await SetStatusAsync(Factory, id, status);
        var before = await SnapshotAsync(Factory, id);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}");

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

        using var response = await CancelAsync(Factory.CreateClient(), $"{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, NotFoundType);
        await AssertUnchangedAsync(Factory, other, before);
    }

    [Fact]
    public async Task Reason_longer_than_500_characters_is_400_under_reason_and_unchanged()
    {
        var id = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, id);
        var json = JsonSerializer.Serialize(new { reason = new string('a', 501) });

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", json);

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationType);
        Assert.Equal("reason", Assert.Single(problem.GetProperty("errors").EnumerateObject()).Name);
        await AssertUnchangedAsync(Factory, id, before);
    }

    [Fact]
    public async Task Body_larger_than_16_KB_is_413_and_unchanged()
    {
        var id = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, id);
        var json = JsonSerializer.Serialize(new { reason = new string('a', 17 * 1024) });

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", json);

        await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, PayloadTooLargeType);
        await AssertUnchangedAsync(Factory, id, before);
    }

    [Fact]
    public async Task Failed_commit_after_the_update_and_insert_were_sent_is_500_and_changes_nothing()
    {
        // The status change and the event are one transaction: if the commit fails, neither is stored.
        var id = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, id);
        var hold = new BlockingCommitInterceptor(failAfterRelease: true);
        var commands = new CapturingCommandInterceptor();
        await using var host = Factory.WithTestHooks(interceptors: [hold, commands]);

        var cancel = CancelAsync(host.CreateClient(), $"{id}", """{"reason":"lost"}""");
        var held = await Task.WhenAny(hold.Holding, cancel, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.True(held == hold.Holding, "The cancel never reached its commit.");
        Assert.Contains(commands.Commands, c => c.Contains("UPDATE \"Ordering\".\"Orders\"", StringComparison.Ordinal));
        Assert.Contains(commands.Commands, c => c.Contains("INSERT INTO \"Ordering\".\"OutboxMessages\"", StringComparison.Ordinal));
        hold.Release();

        using var response = await cancel;
        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, InternalErrorType);
        await AssertUnchangedAsync(Factory, id, before);
    }
}
