namespace Framework.Application.Idempotency;

/// <summary>An idempotency record that must be saved together with the aggregate the current command creates.</summary>
/// <param name="Scope">The <see cref="IIdempotentCommand.IdempotencyScope"/> of the command.</param>
/// <param name="Key">The <see cref="IIdempotentCommand.IdempotencyKey"/> of the command.</param>
/// <param name="Fingerprint">The <see cref="IdempotencyFingerprint"/> of the command.</param>
public sealed record PendingIdempotencyRecord(Guid Scope, string Key, string Fingerprint);
