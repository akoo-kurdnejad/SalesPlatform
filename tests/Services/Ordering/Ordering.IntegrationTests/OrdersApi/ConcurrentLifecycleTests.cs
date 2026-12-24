using System.Globalization;
using System.Net;
using System.Text.Json;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.IntegrationTests.Infrastructure;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>
/// US5, SC-003, FR-015, R12: two changes of one order at the same time. Exactly one wins; the other gets 409, also with
/// If-Match, because the handler's version check cannot see an uncommitted change (plan.md, 412 vs 409).
/// <para>
/// Plain <c>Task.WhenAll</c> does not prove this: one request may commit before the other loads the order, and then the
/// loser sees the new status (no-op or 422) instead of a conflict. So the first commit is held
/// (<see cref="BlockingCommitInterceptor"/>) until PostgreSQL shows the second request waiting on the order's row lock
/// (<see cref="LockWaits"/>). A request in that wait has loaded version 1 and sent <c>UPDATE ... WHERE "Version" = 1</c>, so
/// once the first commits, only the concurrency token can stop it.
/// </para>
/// The order is stored through the main factory: the interceptor holds the <b>first</b> commit of its host, and every race
/// gets a host of its own.
/// </summary>
public class ConcurrentLifecycleTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string ConcurrencyConflictType = "urn:salesplatform:problem:concurrency-conflict";

    private delegate Task<HttpResponseMessage> Change(HttpClient client, Guid orderId);

    private static Change Cancel(params string[] ifMatch) =>
        (client, id) => CancelAsync(client, $"{id}", """{"reason":"race"}""", ifMatch);

    private static Change Confirm(params string[] ifMatch) =>
        (client, id) => ConfirmAsync(client, $"{id}", ifMatch);

    private static List<OutboxMessage> Events<TEvent>(OrderSnapshot snapshot) =>
        [.. snapshot.Outbox.Where(m => m.EventType == typeof(TEvent).FullName)];

    /// <summary>SC-003: ten independent races, half started by a cancel and half by a confirm.</summary>
    public static TheoryData<int, bool> Races()
    {
        var data = new TheoryData<int, bool>();
        for (var race = 1; race <= 10; race++)
            data.Add(race, race % 2 == 1);
        return data;
    }

    [Theory]
    [MemberData(nameof(Races))]
#pragma warning disable xUnit1026   // "race" only names the row, so each of the ten runs is reported on its own
    public async Task Cancel_and_confirm_at_the_same_time_one_wins_the_other_is_409(int race, bool cancelFirst)
#pragma warning restore xUnit1026
    {
        var id = await StoreAsync(Factory, NewOrder());
        var before = await SnapshotAsync(Factory, id);
        var (winner, winnerStatus) = cancelFirst ? (Cancel(), OrderStatus.Cancelled) : (Confirm(), OrderStatus.Confirmed);
        var loser = cancelFirst ? Confirm() : Cancel();

        var (won, lost) = await RaceAsync(id, winner, loser);
        using (won)
        using (lost)
        {
            Assert.Equal(2, await AssertInStatusAsync(won, winnerStatus.ToString()));
            await AssertConflictAsync(lost);
        }

        var after = await SnapshotAsync(Factory, id);
        Assert.Equal(winnerStatus, after.Status);
        Assert.Equal(before.Version + 1, after.Version);
        Assert.Equal(before.Outbox.Count + 1, after.Outbox.Count);   // exactly one new event, the winner's
        if (cancelFirst)
        {
            Assert.Single(Events<OrderCancelledDomainEvent>(after));
            Assert.Empty(Events<OrderConfirmedDomainEvent>(after));
        }
        else
        {
            Assert.Single(Events<OrderConfirmedDomainEvent>(after));
            Assert.Empty(Events<OrderCancelledDomainEvent>(after));
        }

        // The next read shows the winner's change.
        using var read = await GetOrderAsync(Factory.CreateClient(), $"{id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(["\"2\""], read.Headers.GetValues("ETag"));
        Assert.Equal(winnerStatus.ToString(),
            JsonDocument.Parse(await read.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Both_with_If_Match_of_the_version_they_saw_the_second_is_409_not_412(bool cancelFirst)
    {
        // Both pass the handler's check against version 1: neither has committed when the other loads the order.
        var id = await StoreAsync(Factory, NewOrder());
        var winner = cancelFirst ? Cancel("\"1\"") : Confirm("\"1\"");
        var loser = cancelFirst ? Confirm("\"1\"") : Cancel("\"1\"");

        var (won, lost) = await RaceAsync(id, winner, loser);
        using (won)
        using (lost)
        {
            Assert.Equal(2, await AssertInStatusAsync(won, cancelFirst ? "Cancelled" : "Confirmed"));
            await AssertConflictAsync(lost);
        }

        Assert.Equal(2, (await SnapshotAsync(Factory, id)).Version);
    }

    [Fact]
    public async Task Two_cancels_at_the_same_time_one_wins_and_repeating_the_other_is_a_no_op()
    {
        var id = await StoreAsync(Factory, NewOrder());

        var (won, lost) = await RaceAsync(id, Cancel(), Cancel());
        using (won)
        using (lost)
        {
            Assert.Equal(2, await AssertInStatusAsync(won, "Cancelled"));
            await AssertConflictAsync(lost);
        }

        var afterRace = await SnapshotAsync(Factory, id);
        Assert.Single(Events<OrderCancelledDomainEvent>(afterRace));

        // The loser repeats its request: the order is already cancelled, so it is a no-op.
        using var repeated = await Cancel()(Factory.CreateClient(), id);
        Assert.Equal(2, await AssertInStatusAsync(repeated, "Cancelled"));
        await AssertUnchangedAsync(Factory, id, afterRace);
    }

    /// <summary>
    /// Sends <paramref name="first"/>, holds its commit, sends <paramref name="second"/>, and releases the commit only when
    /// the second waits on the order's row lock. Returns both responses; the caller disposes them.
    /// </summary>
    private async Task<(HttpResponseMessage First, HttpResponseMessage Second)> RaceAsync(Guid orderId, Change first, Change second)
    {
        var hold = new BlockingCommitInterceptor(failAfterRelease: false);
        await using var host = Factory.WithTestHooks(interceptors: hold);

        var firstRequest = first(host.CreateClient(), orderId);
        Task<HttpResponseMessage>? secondRequest = null;
        try
        {
            await WaitAsync(hold.Holding, firstRequest, "the first request to hold its commit");
            secondRequest = second(host.CreateClient(), orderId);
            await LockWaits.WaitForAsync(Fixture.ConnectionString, expected: 1, [secondRequest]);
        }
        finally
        {
            hold.Release();
        }

        return (await firstRequest, await secondRequest);
    }

    private static async Task WaitAsync(Task signal, Task request, string what)
    {
        var finished = await Task.WhenAny(signal, request, Task.Delay(TimeSpan.FromSeconds(30)));
        if (finished == request)
            await request;   // surfaces the request's own exception
        Assert.True(finished == signal, $"Timed out waiting for {what}, or the request finished first.");
    }

    /// <summary>A 200 in <paramref name="status"/>; returns the version from the ETag.</summary>
    private static async Task<long> AssertInStatusAsync(HttpResponseMessage response, string status)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)response.StatusCode}: {text}");
        Assert.Equal(status, JsonDocument.Parse(text).RootElement.GetProperty("status").GetString());
        var etag = Assert.Single(response.Headers.GetValues("ETag"));
        return long.Parse(etag.Trim('"'), CultureInfo.InvariantCulture);
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"Expected 409, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ConcurrencyConflictType, JsonDocument.Parse(text).RootElement.GetProperty("type").GetString());
    }
}
