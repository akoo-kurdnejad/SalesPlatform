using Framework.Application.Commands;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Confirms a pending order. Not an <c>IIdempotentCommand</c>: confirming a confirmed order is already a no-op
/// (ADR-0011 Amendment 3).
/// </summary>
/// <param name="ExpectedVersion">
/// The version the caller last saw, if it sent one (If-Match). A different stored version refuses the confirm, unless the
/// order is already confirmed (ADR-0011 Amendment 3 item 7).
/// </param>
public sealed record ConfirmOrderCommand(Guid OrderId, long? ExpectedVersion = null) : ICommand<OrderLifecycleResultDTO>;
