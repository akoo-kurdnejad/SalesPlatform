namespace Ordering.ApplicationService.DTOs.Orders;

/// <summary>One order as it is stored, for display.</summary>
/// <param name="Status">The stored value, also for a status that has no behaviour yet (FR-008).</param>
/// <param name="CreatedAt">In UTC.</param>
/// <param name="Items">In a stable order (item id), which is not the order in which they were placed.</param>
/// <param name="ClosureReason">Reason of the cancel or reject, if one was given; its kind follows from the status (ADR-0011 Amendment 4).</param>
/// <param name="Version">Version of the order; becomes the <c>ETag</c> and is not part of the response body.</param>
public sealed record OrderDetailsDTO(
    Guid OrderId,
    Guid CustomerId,
    string Status,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    string Currency,
    OrderAddressDTO ShippingAddress,
    OrderAddressDTO BillingAddress,
    IReadOnlyList<OrderDetailsItemDTO> Items,
    string? ClosureReason,
    long Version);
