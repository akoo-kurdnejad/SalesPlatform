using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Commands
{
    // Property names (here and in the DTOs) are part of the v1 fingerprint; their order is not. Renaming one needs a new version.
    public sealed record PlaceOrderCommand(
                string IdempotencyKey,
                Guid CustomerId,
                PlaceOrderAddressDTO ShippingAddress,
                PlaceOrderAddressDTO? BillingAddress,
                IReadOnlyList<PlaceOrderItemDTO> Items)
        : ICommand<Guid>, IIdempotentCommand
    {
        // FR-005: a key is unique per customer.
        Guid IIdempotentCommand.IdempotencyScope => CustomerId;
    }
}
