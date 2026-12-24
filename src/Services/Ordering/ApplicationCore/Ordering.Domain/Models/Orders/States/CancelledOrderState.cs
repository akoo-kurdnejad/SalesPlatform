using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;

namespace Ordering.Domain.Models.Orders.States
{
    internal sealed class CancelledOrderState : OrderState
    {
        public override OrderStatus Status => OrderStatus.Cancelled;

        // ADR-0011 Amendment 3: cancelling again is a no-op. The status does not change, so Order.Cancel raises no second
        // event and the reason of the first cancel stays the one on record (Order.ClosureReason, Amendment 4).
        public override void Cancel(Order order, string? reason = null)
        {
        }
    }
}
