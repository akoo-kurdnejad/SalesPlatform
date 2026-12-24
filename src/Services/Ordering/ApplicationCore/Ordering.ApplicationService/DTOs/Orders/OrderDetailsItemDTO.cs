namespace Ordering.ApplicationService.DTOs.Orders;

/// <param name="LineTotal">Unit price × quantity.</param>
public sealed record OrderDetailsItemDTO(
    Guid ProductId,
    Guid ProductVariantId,
    string ProductName,
    decimal UnitPrice,
    string Currency,
    int Quantity,
    decimal LineTotal);
