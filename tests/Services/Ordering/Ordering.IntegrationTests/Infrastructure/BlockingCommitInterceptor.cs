using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ordering.IntegrationTests.Infrastructure;

/// <summary>
/// Holds the <b>first</b> transaction commit of the host after its INSERTs were sent, so its row locks stay held, until
/// <see cref="Release"/>. Then it either lets the commit go through or fails it (the transaction rolls back).
/// Later commits pass untouched. Test-only; enabled through <c>OrderingApiFactory.WithTestHooks</c>.
/// </summary>
public sealed class BlockingCommitInterceptor(bool failAfterRelease) : DbTransactionInterceptor
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource _holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _release = new(0);
    private int _commits;
    private int _released;

    /// <summary>Completes when the first commit is being held.</summary>
    public Task Holding => _holding.Task;

    public void Release()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
            _release.Release();
    }

    public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        if (Interlocked.Increment(ref _commits) != 1)
            return result;

        _holding.SetResult();
        if (!await _release.WaitAsync(Timeout, cancellationToken))
            throw new TimeoutException("The held commit was never released.");

        if (failAfterRelease)
            throw new SimulatedStorageFailureException("Simulated failure of a held commit.");

        return result;
    }
}

/// <summary>The failure the test interceptors inject; never thrown by production code.</summary>
public sealed class SimulatedStorageFailureException(string message) : Exception(message);
