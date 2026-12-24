namespace Ordering.ApplicationService.DTOs.Orders;

/// <summary>One row of a customer's order list: a summary, without the items themselves.</summary>
/// <param name="Status">The stored value, also for a status that has no behaviour yet (FR-008).</param>
/// <param name="ItemCount">Number of item rows, not the sum of their quantities.</param>
/// <param name="CreatedAt">In UTC.</param>
public sealed record OrderSummaryDTO(
    Guid OrderId,
    string Status,
    decimal TotalAmount,
    string Currency,
    int ItemCount,
    DateTimeOffset CreatedAt);
