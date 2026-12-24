using Framework.Application.Commands;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Confirms a pending order. Not an <c>IIdempotentCommand</c>: confirming a confirmed order is already a no-op
/// (ADR-0011 Amendment 3).
/// </summary>
public sealed record ConfirmOrderCommand(Guid OrderId) : ICommand<OrderLifecycleResultDTO>;
