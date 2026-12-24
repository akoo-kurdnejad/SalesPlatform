using Framework.Application.Queries;
using Microsoft.EntityFrameworkCore;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Exceptions;
using Ordering.ApplicationService.Features.Orders.Queries;

namespace Ordering.DataAccess.Queries;

/// <summary>
/// Reads one order straight into its DTO, without the aggregate (ADR-0006). Everything comes from a single SQL command, so
/// the version (the <c>ETag</c>) always belongs to the returned content.
/// </summary>
public sealed class GetOrderByIdQueryHandler(OrderingDbContext context) : IQueryHandler<GetOrderByIdQuery, OrderDetailsDTO>
{
    public async Task<OrderDetailsDTO> HandleAsync(GetOrderByIdQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var order = await context.Set<OrderReadRow>()
            .AsNoTracking()
            .Where(o => o.Id == query.OrderId)
            .Select(o => new OrderDetailsDTO(
                o.Id,
                o.CustomerId,
                o.Status,
                o.CreatedAt,
                o.TotalAmount,
                o.Currency,
                new OrderAddressDTO(o.ShippingCountry, o.ShippingProvince, o.ShippingCity, o.ShippingStreet, o.ShippingPostalCode),
                new OrderAddressDTO(o.BillingCountry, o.BillingProvince, o.BillingCity, o.BillingStreet, o.BillingPostalCode),
                o.Items
                    .OrderBy(i => i.Id)
                    .Select(i => new OrderDetailsItemDTO(
                        i.ProductId,
                        i.ProductVariantId,
                        i.ProductName,
                        i.UnitPriceAmount,
                        i.UnitPriceCurrency,
                        i.Quantity,
                        i.UnitPriceAmount * i.Quantity))   // same rule as OrderItem.TotalPrice
                    .ToList(),
                o.ClosureReason,
                o.Version))
            .AsSingleQuery()
            .SingleOrDefaultAsync(cancellationToken);

        return order ?? throw new OrderNotFoundException(query.OrderId);
    }
}
