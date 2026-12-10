namespace Framework.Application.Idempotency;

/// <summary>
/// Marks a command whose repeated dispatch with the same key must not repeat its effect (ADR-0013).
/// A command that implements it creates exactly one aggregate and returns that aggregate's <see cref="Guid"/> id.
/// </summary>
/// <remarks>
/// The fingerprint of the command (<see cref="IdempotencyFingerprint"/>) is computed from its public properties sorted
/// by name, so the order in which they are declared has no effect. Renaming a property (here or in a nested type)
/// changes the fingerprint and needs a new fingerprint version.
/// </remarks>
public interface IIdempotentCommand
{
    /// <summary>The caller's key for this request; unique within <see cref="IdempotencyScope"/>.</summary>
    string IdempotencyKey { get; }

    /// <summary>The owner within which <see cref="IdempotencyKey"/> is unique (for example the customer).</summary>
    Guid IdempotencyScope { get; }
}
