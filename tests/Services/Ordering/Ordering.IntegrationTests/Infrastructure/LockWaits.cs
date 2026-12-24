using Npgsql;

namespace Ordering.IntegrationTests.Infrastructure;

/// <summary>Observes PostgreSQL directly: how many sessions of the test database are waiting on a lock.</summary>
internal static class LockWaits
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Waits until exactly <paramref name="expected"/> sessions wait on a lock. Fails early if one of
    /// <paramref name="requests"/> finishes first: a request that should be blocked was not.
    /// </summary>
    public static async Task WaitForAsync(string connectionString, int expected, IReadOnlyCollection<Task> requests)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var query = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
            connection);

        var deadline = DateTime.UtcNow + Timeout;
        long waiting = 0;
        while (DateTime.UtcNow < deadline)
        {
            var finished = requests.FirstOrDefault(r => r.IsCompleted);
            if (finished is not null)
            {
                await finished;   // surfaces its exception, if any
                Assert.Fail("A request finished while it should still be blocked on a lock held by another request.");
            }

            waiting = (long)(await query.ExecuteScalarAsync())!;
            if (waiting == expected)
                return;

            await Task.Delay(20);
        }

        Assert.Fail($"Timed out waiting for {expected} sessions in a lock wait; last count was {waiting}.");
    }
}
