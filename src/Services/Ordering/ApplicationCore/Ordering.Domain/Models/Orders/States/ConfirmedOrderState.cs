using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;

namespace Ordering.Domain.Models.Orders.States
{
    internal sealed class ConfirmedOrderState : OrderState
    {
        public override OrderStatus Status => OrderStatus.Confirmed;

        // ADR-0011 Amendment 3: confirming again is a no-op. The status does not change, so Order.Confirm raises no
        // second event.
        public override void Confirm(Order order)
        {
        }

        public override void Cancel(Order order, string? reason = null)
        {
            order.SetState(new CancelledOrderState());
        }
    }
}
