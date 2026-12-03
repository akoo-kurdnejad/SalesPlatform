using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.Domain.Tests.TestData;

/// <summary>
/// Builders for valid domain objects, so each test only spells out what it cares about.
/// </summary>
internal static class OrderMother
{
    public static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

    public static Address Address(string city = "Tehran") =>
        Models.Orders.ValueObjects.Address.Create("Iran", "Tehran", city, "Valiasr St.", "1234567890");

    public static OrderItemInput Item(decimal unitPrice = 100m, int quantity = 1, string currency = "IRR", Guid? productId = null, Guid? variantId = null) =>
        new(new ProductId(productId ?? Guid.NewGuid()),
            new ProductVariantId(variantId ?? Guid.NewGuid()),
            "Test product",
            "sku-001",
            Money.Create(unitPrice, currency),
            Quantity.Create(quantity));

    public static Order PendingOrder(params OrderItemInput[] items) =>
        Order.Create(
            CustomerId.New(),
            Address(),
            billingAddress: null,
            items.Length == 0 ? [Item()] : items,
            Now);

    /// <summary>
    /// Builds an Order the way EF Core materializes one: private parameterless constructor, then mapped
    /// properties set through their private setters. Nothing else (no repository, no state restoration) runs.
    /// </summary>
    public static Order Materialized(OrderStatus status)
    {
        var order = (Order)Activator.CreateInstance(typeof(Order), nonPublic: true)!;
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, status);
        return order;
    }
}
