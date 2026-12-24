namespace Ordering.ApplicationService.DTOs.Orders;

/// <param name="Province">Empty when the order was placed without one.</param>
public sealed record OrderAddressDTO(
    string Country,
    string Province,
    string City,
    string Street,
    string PostalCode);
