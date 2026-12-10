namespace Framework.Application.Idempotency;

/// <summary>
/// The idempotency key was already used within the same scope for a command with different content (FR-007).
/// A caller error, not a business-rule violation; it deliberately does not derive from DomainException
/// (HTTP 422 <c>urn:salesplatform:problem:idempotency-key-reused</c>, ADR-0017). The message never contains request content.
/// </summary>
public sealed class IdempotencyKeyReusedException : Exception
{
    public IdempotencyKeyReusedException(Guid scope, string key)
        : base("The idempotency key was already used for a different request in the same scope.")
    {
        Scope = scope;
        Key = key;
    }

    /// <summary>The scope in which <see cref="Key"/> was reused.</summary>
    public Guid Scope { get; }

    /// <summary>The reused idempotency key.</summary>
    public string Key { get; }
}
