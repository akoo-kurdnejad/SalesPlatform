using Ordering.Domain.Models.Orders.Enums;

namespace Ordering.Domain.Models.Orders.Exception
{
    /// <summary>
    /// A persisted <see cref="OrderStatus"/> has no state class yet, so the order cannot perform any behaviour.
    /// This is a data or programming error, not a business-rule violation by the caller, so it deliberately does
    /// not derive from <see cref="DomainException"/> and surfaces as HTTP 500 (ADR-0011 Amendment 2, ADR-0017).
    /// </summary>
    public sealed class UnsupportedOrderStatusException : System.Exception
    {
        public UnsupportedOrderStatusException(OrderStatus status)
            : base($"Unsupported order status '{status}'.")
        {
            Status = status;
        }

        public OrderStatus Status { get; }
    }
}
