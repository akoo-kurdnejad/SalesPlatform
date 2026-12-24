namespace Ordering.ApplicationService.Exceptions;

/// <summary>
/// The caller expected another version of the order, and the order is not in the requested status yet. Thrown before
/// anything is changed; a change made while this request runs is a concurrency conflict instead (409). It deliberately does
/// not derive from DomainException (HTTP 412 <c>urn:salesplatform:problem:precondition-failed</c>, ADR-0017 Amendment 2).
/// </summary>
public sealed class OrderVersionMismatchException : Exception
{
    public OrderVersionMismatchException(Guid orderId, long expectedVersion, long actualVersion)
        : base($"Order '{orderId}' has version {actualVersion}, but version {expectedVersion} was expected.")
    {
        OrderId = orderId;
        ExpectedVersion = expectedVersion;
        ActualVersion = actualVersion;
    }

    public Guid OrderId { get; }

    public long ExpectedVersion { get; }

    public long ActualVersion { get; }
}
