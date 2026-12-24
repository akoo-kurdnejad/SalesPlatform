using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ordering.IntegrationTests.Infrastructure;

/// <summary>
/// Turns off index scans on every connection the host opens, so PostgreSQL has to sort the rows itself. A query whose order
/// only looks right because an index happens to return rows in that order fails under it. Test-only; enabled through
/// <c>OrderingApiFactory.WithTestHooks</c>. Npgsql resets session settings when a connection returns to the pool.
/// </summary>
public sealed class NoIndexScanInterceptor : DbConnectionInterceptor
{
    private const string Settings = "SET enable_indexscan = off; SET enable_indexonlyscan = off; SET enable_bitmapscan = off;";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = Settings;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Settings;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
