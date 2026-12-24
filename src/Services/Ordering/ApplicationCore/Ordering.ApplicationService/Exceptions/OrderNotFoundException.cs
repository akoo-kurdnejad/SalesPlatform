namespace Ordering.ApplicationService.Exceptions;

/// <summary>
/// No order has the requested id. Thrown by queries and commands alike. It deliberately does not derive from
/// DomainException, which would make it a 422 (HTTP 404 <c>urn:salesplatform:problem:not-found</c>, ADR-0017 Amendment 2).
/// </summary>
public sealed class OrderNotFoundException : Exception
{
    public OrderNotFoundException(Guid orderId)
        : base($"Order '{orderId}' was not found.")
    {
        OrderId = orderId;
    }

    public Guid OrderId { get; }
}
