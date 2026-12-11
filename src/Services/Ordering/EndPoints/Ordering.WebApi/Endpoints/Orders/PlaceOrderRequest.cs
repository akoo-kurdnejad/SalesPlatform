namespace Ordering.WebApi.Endpoints.Orders;

/// <summary>
/// Body of POST /api/orders (contracts/place-order.openapi.yaml). Internal callers only: unit price and product name
/// come from the caller because Pricing does not exist yet (FR-014). No validation attributes: every rule lives in
/// <c>PlaceOrderCommandValidator</c>, so missing values arrive as null or default and are reported there.
/// </summary>
public sealed record PlaceOrderRequest(
    Guid CustomerId,
    PlaceOrderAddressRequest? ShippingAddress,
    PlaceOrderAddressRequest? BillingAddress,
    IReadOnlyList<PlaceOrderItemRequest?>? Items);

public sealed record PlaceOrderAddressRequest(
    string? Country,
    string? Province,
    string? City,
    string? Street,
    string? PostalCode);

public sealed record PlaceOrderItemRequest(
    Guid ProductId,
    Guid ProductVariantId,
    string? ProductName,
    string? Sku,
    decimal UnitPriceAmount,
    string? Currency,
    int Quantity);
