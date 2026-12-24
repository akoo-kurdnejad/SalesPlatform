using Framework.Application.Commands;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Cancels an order. Not an <c>IIdempotentCommand</c>: cancelling a cancelled order is already a no-op (ADR-0011 Amendment 3).
/// </summary>
/// <param name="Reason">As sent; the handler trims it, and a blank reason means none.</param>
/// <param name="ExpectedVersion">
/// The version the caller last saw, if it sent one (If-Match). A different stored version refuses the cancel, unless the order
/// is already cancelled (ADR-0011 Amendment 3 item 7).
/// </param>
public sealed record CancelOrderCommand(Guid OrderId, string? Reason, long? ExpectedVersion = null) : ICommand<OrderLifecycleResultDTO>;
