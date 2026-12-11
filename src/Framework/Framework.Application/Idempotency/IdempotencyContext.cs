namespace Framework.Application.Idempotency;

/// <summary>
/// Per-request (lifetime-scope) state of one idempotent command (ADR-0013):
/// <list type="bullet">
/// <item><see cref="Pending"/> tells the service's unit of work to save an idempotency record together with the
/// aggregate the command creates, in the same transaction;</item>
/// <item><see cref="WasReplayed"/> tells the endpoint that the result came from an earlier request.</item>
/// </list>
/// </summary>
public sealed class IdempotencyContext
{
    /// <summary>The record to save with the current command's aggregate, or <see langword="null"/> if there is none.</summary>
    public PendingIdempotencyRecord? Pending { get; private set; }

    /// <summary>Whether the current command's result was returned from an earlier, committed request.</summary>
    public bool WasReplayed { get; private set; }

    /// <summary>Registers the record to save with the aggregate the current command creates.</summary>
    /// <exception cref="InvalidOperationException">An idempotent command already started in this scope.</exception>
    public void Begin(Guid scope, string key, string fingerprint)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentException.ThrowIfNullOrEmpty(fingerprint);

        if (Pending is not null || WasReplayed)
            throw new InvalidOperationException("An idempotent command has already started in this scope; one scope handles one idempotent command.");

        Pending = new PendingIdempotencyRecord(scope, key, fingerprint);
    }

    /// <summary>Records that the result was replayed; nothing is left to save.</summary>
    public void MarkReplayed()
    {
        Pending = null;
        WasReplayed = true;
    }
}
