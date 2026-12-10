namespace Framework.Application.Idempotency;

/// <summary>Reads idempotency records. Each service implements it over its own database (ADR-0013).</summary>
public interface IIdempotencyStore
{
    /// <summary>Finds the record for <paramref name="key"/> within <paramref name="scope"/> in the current unit of work.</summary>
    Task<IdempotencyEntry?> FindAsync(Guid scope, string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the committed record for <paramref name="key"/> within <paramref name="scope"/> using a fresh unit of
    /// work, because the current one is unusable after its save failed with <see cref="IdempotencyKeyConflictException"/>.
    /// </summary>
    Task<IdempotencyEntry?> FindCommittedAsync(Guid scope, string key, CancellationToken cancellationToken = default);
}
