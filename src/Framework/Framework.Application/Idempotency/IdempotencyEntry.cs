namespace Framework.Application.Idempotency;

/// <summary>A committed idempotency record: the fingerprint of the original command and the id it produced.</summary>
/// <param name="Fingerprint">The <see cref="IdempotencyFingerprint"/> of the original command.</param>
/// <param name="ResultId">The id of the aggregate the original command created.</param>
public sealed record IdempotencyEntry(string Fingerprint, Guid ResultId);
