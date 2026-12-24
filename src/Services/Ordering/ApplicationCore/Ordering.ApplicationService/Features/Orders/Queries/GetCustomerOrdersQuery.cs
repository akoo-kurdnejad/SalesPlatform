using Framework.Application.Queries;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Queries;

/// <summary>
/// One page of a customer's orders, newest first (then by id, so pages never overlap). <paramref name="Page"/> starts at 1.
/// Limits and defaults: <see cref="GetCustomerOrdersQueryValidator"/>. The handler lives in DataAccess.
/// </summary>
public sealed record GetCustomerOrdersQuery(Guid CustomerId, int Page, int PageSize) : IQuery<OrderSummaryPageDTO>;
