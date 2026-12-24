using Framework.Application.Queries;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Queries;

/// <summary>One order by id; an unknown id throws <see cref="Exceptions.OrderNotFoundException"/>. The handler lives in DataAccess.</summary>
public sealed record GetOrderByIdQuery(Guid OrderId) : IQuery<OrderDetailsDTO>;
