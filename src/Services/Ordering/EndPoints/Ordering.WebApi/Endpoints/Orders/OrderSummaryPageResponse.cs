using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.WebApi.Endpoints.Orders;

/// <summary>Body of GET /api/orders (spec 002 contracts/orders.openapi.yaml).</summary>
public sealed record OrderSummaryPageResponse(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<OrderSummaryResponse> Items)
{
    internal static OrderSummaryPageResponse From(OrderSummaryPageDTO page) =>
        new(page.Page, page.PageSize, page.TotalCount, [.. page.Items.Select(OrderSummaryResponse.From)]);
}

/// <param name="ItemCount">Number of item rows, not the sum of their quantities.</param>
public sealed record OrderSummaryResponse(
    Guid OrderId,
    string Status,
    decimal TotalAmount,
    string Currency,
    int ItemCount,
    DateTimeOffset CreatedAt)
{
    internal static OrderSummaryResponse From(OrderSummaryDTO order) =>
        new(order.OrderId, order.Status, order.TotalAmount, order.Currency, order.ItemCount, order.CreatedAt);
}
