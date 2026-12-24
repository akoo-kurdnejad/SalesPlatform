using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.WebApi.Endpoints.Orders;

/// <summary>Body of a cancel or confirm (contracts/orders.openapi.yaml, OrderLifecycleResult). The version is sent as the ETag header only.</summary>
public sealed record OrderLifecycleResponse(Guid OrderId, string Status)
{
    internal static OrderLifecycleResponse From(OrderLifecycleResultDTO result) => new(result.OrderId, result.Status);
}
