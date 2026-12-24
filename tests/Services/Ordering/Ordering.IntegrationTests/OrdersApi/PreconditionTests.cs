using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Enums;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>
/// US5, FR-017 over real HTTP: the optional If-Match of cancel and confirm, checked by the handler in the order of
/// plan.md (4 target status → no-op, 5 version → 412, 6 transition → 422). Every refused request leaves the order, its
/// version and the outbox exactly as they were.
/// </summary>
public class PreconditionTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string PreconditionFailedType = "urn:salesplatform:problem:precondition-failed";
    private const string BusinessRuleType = "urn:salesplatform:problem:business-rule";
    private const string ValidationType = "urn:salesplatform:problem:validation";

    private static List<OutboxMessage> Events<TEvent>(OrderSnapshot snapshot) =>
        [.. snapshot.Outbox.Where(m => m.EventType == typeof(TEvent).FullName)];

    /// <summary>A 200 in <paramref name="status"/>; returns the version from the ETag.</summary>
    private static async Task<long> AssertInStatusAsync(HttpResponseMessage response, string status)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)response.StatusCode}: {text}");
        Assert.Equal(status, JsonDocument.Parse(text).RootElement.GetProperty("status").GetString());
        var etag = Assert.Single(response.Headers.GetValues("ETag"));
        return long.Parse(etag.Trim('"'), CultureInfo.InvariantCulture);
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

    /// <summary>A Pending order changed to version 2 by a confirm or a cancel over HTTP.</summary>
    private async Task<Guid> StoreAtVersion2Async(OrderStatus status)
    {
        var id = await StoreAsync(Factory, NewOrder());
        using var response = status == OrderStatus.Confirmed
            ? await ConfirmAsync(Factory.CreateClient(), $"{id}")
            : await CancelAsync(Factory.CreateClient(), $"{id}", """{"reason":"first"}""");
        Assert.Equal(2, await AssertInStatusAsync(response, status.ToString()));
        return id;
    }

    // ---- the version matches, or no header ------------------------------------------------------------------------

    [Fact]
    public async Task Cancel_with_the_current_version_is_done()
    {
        var id = await StoreAsync(Factory, NewOrder());

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", null, "\"1\"");

        Assert.Equal(2, await AssertInStatusAsync(response, "Cancelled"));
        Assert.Single(Events<OrderCancelledDomainEvent>(await SnapshotAsync(Factory, id)));
    }

    [Fact]
    public async Task Confirm_with_the_current_version_is_done()
    {
        var id = await StoreAsync(Factory, NewOrder());

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}", "\"1\"");

        Assert.Equal(2, await AssertInStatusAsync(response, "Confirmed"));
        Assert.Single(Events<OrderConfirmedDomainEvent>(await SnapshotAsync(Factory, id)));
    }

    [Fact]
    public async Task Without_the_header_a_changed_order_is_cancelled_as_before()
    {
        var id = await StoreAtVersion2Async(OrderStatus.Confirmed);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}");

        Assert.Equal(3, await AssertInStatusAsync(response, "Cancelled"));
    }

    // ---- 5: an old version on an order that is not in the target status -------------------------------------------

    [Fact]
    public async Task Cancel_with_an_old_version_of_a_confirmed_order_is_412_and_changes_nothing()
    {
        var id = await StoreAtVersion2Async(OrderStatus.Confirmed);
        var before = await SnapshotAsync(Factory, id);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", """{"reason":"too late"}""", "\"1\"");

        var problem = await AssertProblemAsync(response, HttpStatusCode.PreconditionFailed, PreconditionFailedType);
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.DoesNotContain(id.ToString(), problem.GetRawText(), StringComparison.OrdinalIgnoreCase);
        await AssertUnchangedAsync(Factory, id, before);
    }

    [Fact]
    public async Task Confirm_with_an_old_version_of_a_pending_order_is_412_and_changes_nothing()
    {
        // A Pending order at version 2: nothing in the domain does that yet, so the version is moved with raw SQL.
        var id = await StoreAsync(Factory, NewOrder());
        await SetVersionAsync(id, 2);
        var before = await SnapshotAsync(Factory, id);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}", "\"1\"");

        await AssertProblemAsync(response, HttpStatusCode.PreconditionFailed, PreconditionFailedType);
        await AssertUnchangedAsync(Factory, id, before);
    }

    [Fact]
    public async Task Newer_version_than_the_stored_one_is_412_as_well()
    {
        var id = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, id);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", null, "\"2\"");

        await AssertProblemAsync(response, HttpStatusCode.PreconditionFailed, PreconditionFailedType);
        await AssertUnchangedAsync(Factory, id, before);
    }

    // ---- 4 before 5: in the target status the version is ignored ---------------------------------------------------

    [Fact]
    public async Task Cancel_of_a_cancelled_order_with_an_old_version_is_a_no_op_200_with_the_current_ETag()
    {
        // The first cancel was done with If-Match "1", its response was lost, and the same request is sent again.
        var id = await StoreAtVersion2Async(OrderStatus.Cancelled);
        var before = await SnapshotAsync(Factory, id);

        using var response = await CancelAsync(Factory.CreateClient(), $"{id}", """{"reason":"second"}""", "\"1\"");

        Assert.Equal(2, await AssertInStatusAsync(response, "Cancelled"));
        await AssertUnchangedAsync(Factory, id, before);
        var cancel = Assert.Single(Events<OrderCancelledDomainEvent>(before));
        Assert.Equal("first", JsonDocument.Parse(cancel.Payload).RootElement.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Confirm_of_a_confirmed_order_with_an_old_version_is_a_no_op_200_with_the_current_ETag()
    {
        var id = await StoreAtVersion2Async(OrderStatus.Confirmed);
        var before = await SnapshotAsync(Factory, id);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}", "\"1\"");

        Assert.Equal(2, await AssertInStatusAsync(response, "Confirmed"));
        await AssertUnchangedAsync(Factory, id, before);
        Assert.Single(Events<OrderConfirmedDomainEvent>(before));
    }

    // ---- 5 before 6: a transition that is not allowed ----------------------------------------------------------------

    [Fact]
    public async Task Confirm_of_a_cancelled_order_with_its_current_version_is_422()
    {
        var id = await StoreAtVersion2Async(OrderStatus.Cancelled);
        var before = await SnapshotAsync(Factory, id);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}", "\"2\"");

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, BusinessRuleType);
        await AssertUnchangedAsync(Factory, id, before);
    }

    [Fact]
    public async Task Confirm_of_a_cancelled_order_with_an_old_version_is_412_not_422()
    {
        var id = await StoreAtVersion2Async(OrderStatus.Cancelled);
        var before = await SnapshotAsync(Factory, id);

        using var response = await ConfirmAsync(Factory.CreateClient(), $"{id}", "\"1\"");

        await AssertProblemAsync(response, HttpStatusCode.PreconditionFailed, PreconditionFailedType);
        await AssertUnchangedAsync(Factory, id, before);
    }

    // ---- 2: the format is checked before the order is loaded ------------------------------------------------------

    [Theory]
    [InlineData("cancel", "W/\"2\"")]
    [InlineData("cancel", "*")]
    [InlineData("cancel", "2")]
    [InlineData("confirm", "W/\"2\"")]
    [InlineData("confirm", "*")]
    [InlineData("confirm", "2")]
    public async Task Malformed_If_Match_is_400_even_when_the_order_is_in_the_target_status(string endpoint, string ifMatch)
    {
        var id = await StoreAtVersion2Async(endpoint == "cancel" ? OrderStatus.Cancelled : OrderStatus.Confirmed);
        var before = await SnapshotAsync(Factory, id);

        using var response = endpoint == "cancel"
            ? await CancelAsync(Factory.CreateClient(), $"{id}", null, ifMatch)
            : await ConfirmAsync(Factory.CreateClient(), $"{id}", ifMatch);

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationType);
        Assert.Equal(["If-Match"], problem.GetProperty("errors").EnumerateObject().Select(e => e.Name));
        await AssertUnchangedAsync(Factory, id, before);
    }

    private async Task SetVersionAsync(Guid orderId, long version)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Ordering"."Orders" SET "Version" = {version} WHERE "Id" = {orderId}""");
        Assert.Equal(1, rows);
    }
}
