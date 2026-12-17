using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ordering.IntegrationTests.Infrastructure;

/// <summary>
/// Keeps the text of every SQL command EF Core prepares, sync or async, in order. Test-only; enabled through
/// <c>OrderingApiFactory.WithTestHooks</c>.
/// </summary>
public sealed class CapturingCommandInterceptor : DbCommandInterceptor
{
    private readonly ConcurrentQueue<string> _commands = new();

    public IReadOnlyList<string> Commands => [.. _commands];

    public void Clear() => _commands.Clear();

    public override DbCommand CommandInitialized(CommandEndEventData eventData, DbCommand result)
    {
        _commands.Enqueue(result.CommandText);
        return result;
    }
}
