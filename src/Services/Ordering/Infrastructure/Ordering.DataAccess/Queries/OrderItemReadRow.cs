namespace Ordering.DataAccess.Queries;

/// <summary>One row of <c>Ordering.OrderItems</c> for queries. Same rules as <see cref="OrderReadRow"/>.</summary>
internal sealed class OrderItemReadRow
{
    public Guid Id { get; init; }

    public Guid OrderId { get; init; }

    public Guid ProductId { get; init; }

    public Guid ProductVariantId { get; init; }

    public required string ProductName { get; init; }

    public int Quantity { get; init; }

    public decimal UnitPriceAmount { get; init; }

    public required string UnitPriceCurrency { get; init; }
}
