namespace Framework.Application.Idempotency;

/// <summary>
/// Thrown by a service's persistence layer when saving an idempotency record hits the unique key of a record that a
/// concurrent request has committed in the meantime. The idempotency decorator handles it; it never reaches a caller.
/// </summary>
public sealed class IdempotencyKeyConflictException : Exception
{
    public IdempotencyKeyConflictException()
        : base("An idempotency record with the same scope and key was committed concurrently.")
    {
    }

    public IdempotencyKeyConflictException(string message)
        : base(message)
    {
    }

    public IdempotencyKeyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
