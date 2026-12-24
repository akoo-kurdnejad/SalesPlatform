using Ordering.ApplicationService.Exceptions;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// The optional If-Match of a lifecycle change (data-model.md §3, plan.md checks 4 and 5). Called after the order is loaded
/// and before it is changed, so a refused request creates no event.
/// </summary>
internal static class OrderPrecondition
{
    /// <summary>
    /// An order already in <paramref name="targetStatus"/> passes whatever version was expected: repeating a change whose
    /// response was lost is a no-op, not an error (ADR-0011 Amendment 3 item 7). Otherwise a different version is a 412,
    /// checked before the transition itself (422).
    /// </summary>
    public static void ThrowIfVersionMismatch(Order order, OrderStatus targetStatus, long? expectedVersion)
    {
        if (order.Status == targetStatus)
            return;

        if (expectedVersion is { } expected && expected != order.Version)
            throw new OrderVersionMismatchException(order.Id.Value, expected, order.Version);
    }
}
