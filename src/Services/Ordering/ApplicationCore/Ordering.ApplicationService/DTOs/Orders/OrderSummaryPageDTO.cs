namespace Ordering.ApplicationService.DTOs.Orders;

/// <summary>
/// One page of a customer's orders, newest first. <paramref name="TotalCount"/> counts all of the customer's orders, so it
/// stays correct for a customer without orders and for a page after the last one, where <paramref name="Items"/> is empty.
/// </summary>
public sealed record OrderSummaryPageDTO(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<OrderSummaryDTO> Items);
