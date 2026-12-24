using System.ComponentModel.DataAnnotations;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.WebApi.Endpoints.Orders;

/// <summary>Body of GET /api/orders/{id} (spec 002 contracts/orders.openapi.yaml). The version is sent as the ETag header only.</summary>
/// <param name="ClosureReason">
/// Reason of the cancel or reject, always written: <c>null</c> without one (ADR-0011 Amendment 4). <c>MaxLength</c> only
/// documents the limit in OpenAPI; the order enforces it (the validator's limit equals the order's, which a test checks).
/// </param>
public sealed record OrderDetailsResponse(
    Guid OrderId,
    Guid CustomerId,
    string Status,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    string Currency,
    OrderAddressResponse ShippingAddress,
    OrderAddressResponse BillingAddress,
    IReadOnlyList<OrderItemResponse> Items,
    [property: MaxLength(CancelOrderCommandValidator.MaxReasonLength)] string? ClosureReason)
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
            [.. order.Items.Select(OrderItemResponse.From)],
            order.ClosureReason);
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
