using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.WebApi.Endpoints.Orders;

/// <summary>Body of GET /api/orders/{id} (spec 002 contracts/orders.openapi.yaml). The version is sent as the ETag header only.</summary>
public sealed record OrderDetailsResponse(
    Guid OrderId,
    Guid CustomerId,
    string Status,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    string Currency,
    OrderAddressResponse ShippingAddress,
    OrderAddressResponse BillingAddress,
    IReadOnlyList<OrderItemResponse> Items)
{
    internal static OrderDetailsResponse From(OrderDetailsDTO order) =>
        new(order.OrderId,
            order.CustomerId,
            order.Status,
            order.CreatedAt,
            order.TotalAmount,
            order.Currency,
            OrderAddressResponse.From(order.ShippingAddress),
            OrderAddressResponse.From(order.BillingAddress),
            [.. order.Items.Select(OrderItemResponse.From)]);
}

public sealed record OrderAddressResponse(
    string Country,
    string Province,
    string City,
    string Street,
    string PostalCode)
{
    internal static OrderAddressResponse From(OrderAddressDTO address) =>
        new(address.Country, address.Province, address.City, address.Street, address.PostalCode);
}

public sealed record OrderItemResponse(
    Guid ProductId,
    Guid ProductVariantId,
    string ProductName,
    decimal UnitPrice,
    string Currency,
    int Quantity,
    decimal LineTotal)
{
    internal static OrderItemResponse From(OrderDetailsItemDTO item) =>
        new(item.ProductId, item.ProductVariantId, item.ProductName, item.UnitPrice, item.Currency, item.Quantity, item.LineTotal);
}
