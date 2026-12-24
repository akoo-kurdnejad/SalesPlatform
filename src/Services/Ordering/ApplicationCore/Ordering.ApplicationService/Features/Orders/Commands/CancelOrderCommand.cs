using Framework.Application.Commands;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Cancels an order. Not an <c>IIdempotentCommand</c>: cancelling a cancelled order is already a no-op (ADR-0011 Amendment 3).
/// </summary>
/// <param name="Reason">As sent; the handler trims it, and a blank reason means none.</param>
public sealed record CancelOrderCommand(Guid OrderId, string? Reason) : ICommand<OrderLifecycleResultDTO>;
