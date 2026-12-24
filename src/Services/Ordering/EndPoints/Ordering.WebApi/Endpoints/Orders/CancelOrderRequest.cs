namespace Ordering.WebApi.Endpoints.Orders;

/// <summary>
/// Optional body of POST /api/orders/{id}/cancel (spec 002 contracts/orders.openapi.yaml). No body, <c>{}</c> and an empty or
/// blank reason all mean no reason (R11).
/// </summary>
public sealed record CancelOrderRequest(string? Reason);
