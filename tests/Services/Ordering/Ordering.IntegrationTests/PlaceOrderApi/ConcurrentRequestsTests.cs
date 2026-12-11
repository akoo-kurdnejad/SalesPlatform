using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Ordering.IntegrationTests.Infrastructure;
using Ordering.IntegrationTests.Idempotency;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>
/// US6 and SC-001 (concurrent): requests with one key at the same time create exactly one order.
/// <para>
/// Plain <c>Task.WhenAll</c> does not prove the conflict path: one request may commit before the others look the key
/// up, and they replay from the normal lookup. So the first commit is held (<see cref="BlockingCommitInterceptor"/>)
/// until PostgreSQL shows every other request waiting on the key's primary-key lock. A request in that wait has
/// already missed the lookup and sent its INSERT, so its replay can only come from 23505 → conflict → committed record.
/// </para>
/// </summary>
public class ConcurrentRequestsTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Theory]
    [InlineData(2)]    // scenarios 1 and 2
    [InlineData(10)]   // SC-001
    public async Task Concurrent_requests_with_one_key_create_one_order_and_all_get_its_id(int requestCount)
    {
        var hold = new BlockingCommitInterceptor(failAfterRelease: false);
        await using var host = Factory.WithTestHooks(interceptors: hold);
        var body = Valid();

        // Every request is prepared and released together.
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = Enumerable.Range(0, requestCount)
            .Select(_ => SendWhenStartedAsync(host, start.Task, "us6-concurrent", body))
            .ToList();
        start.SetResult();

        try
        {
            await WaitAsync(hold.Holding, requests, "the first request to hold its commit");
            var others = requests.Where(r => !r.IsCompleted).ToList();
            await LockWaits.WaitForAsync(Fixture.ConnectionString, expected: requestCount - 1, others);
        }
        finally
        {
            hold.Release();
        }

        var responses = await Task.WhenAll(requests);
        try
        {
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
            var orderIds = await Task.WhenAll(responses.Select(OrderIdAsync));
            Assert.Single(orderIds.Distinct());
            Assert.Equal(requestCount - 1, responses.Count(WasReplayed));
            Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    [Fact]
    public async Task Request_waiting_on_a_key_whose_first_request_fails_creates_the_order_itself()
    {
        // Scenario 3: the first request holds the key and then fails; the waiting one is not blocked forever and does
        // not replay a result that never existed.
        var hold = new BlockingCommitInterceptor(failAfterRelease: true);
        await using var host = Factory.WithTestHooks(interceptors: hold);
        var body = Valid();

        var first = SendWhenStartedAsync(host, Task.CompletedTask, "us6-first-fails", body);
        await WaitAsync(hold.Holding, [first], "the first request to hold its commit");
        var second = SendWhenStartedAsync(host, Task.CompletedTask, "us6-first-fails", body);
        try
        {
            await LockWaits.WaitForAsync(Fixture.ConnectionString, expected: 1, [second]);
        }
        finally
        {
            hold.Release();
        }

        using var failed = await first;
        using var created = await second;
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.False(WasReplayed(created));

        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
        var record = Assert.Single(await IdempotencyTestData.RecordsAsync(Factory));
        Assert.Equal(await OrderIdAsync(created), record.ResultId.Value);
    }

    /// <summary>Each request has its own client and message; it is sent once <paramref name="start"/> completes.</summary>
    private static async Task<HttpResponseMessage> SendWhenStartedAsync(
        WebApplicationFactory<Program> host, Task start, string key, JsonNode body)
    {
        var client = host.CreateClient();
        using var request = Post(key, body.DeepClone());
        await start;
        return await client.SendAsync(request);
    }

    private static async Task WaitAsync(Task signal, IEnumerable<Task> requests, string what)
    {
        var pending = requests.ToList();
        var finished = await Task.WhenAny([signal, Task.Delay(TimeSpan.FromSeconds(30)), .. pending]);
        if (finished != signal && pending.Contains(finished))
            await finished;   // surfaces the request's own exception
        Assert.True(finished == signal, $"Timed out waiting for {what}.");
    }
}
