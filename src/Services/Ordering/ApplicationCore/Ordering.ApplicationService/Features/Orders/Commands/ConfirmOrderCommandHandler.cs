using Framework.Application.Commands;
using Framework.Application.Persistence;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Exceptions;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Confirms through the aggregate, so the lifecycle rules stay in its states (data-model.md §3). The status change, the
/// version bump and the event are saved in one commit. Confirming a confirmed order changes nothing, so nothing is written.
/// An expected version is checked after the target status and before the transition (plan.md, checks 4 to 6); a change
/// committed by another request after the load is caught by the concurrency token instead (409).
/// </summary>
public sealed class ConfirmOrderCommandHandler(IOrderRepository orderRepository, IUnitOfWork unitOfWork)
    : ICommandHandler<ConfirmOrderCommand, OrderLifecycleResultDTO>
{
    public async Task<OrderLifecycleResultDTO> HandleAsync(ConfirmOrderCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var order = await orderRepository.GetByIdAsync(new OrderId(command.OrderId), cancellationToken)
            ?? throw new OrderNotFoundException(command.OrderId);

        OrderPrecondition.ThrowIfVersionMismatch(order, OrderStatus.Confirmed, command.ExpectedVersion);
        order.Confirm();
        await unitOfWork.CommitAsync(cancellationToken);

        // After the commit: the version is the stored one, bumped by the save or unchanged by a no-op.
        return new OrderLifecycleResultDTO(order.Id.Value, order.Status.ToString(), order.Version);
    }
}
