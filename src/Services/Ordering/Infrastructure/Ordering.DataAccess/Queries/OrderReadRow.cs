namespace Ordering.DataAccess.Queries;

/// <summary>
/// One row of <c>Ordering.Orders</c> for queries: plain types only, so a query handler never touches the aggregate (ADR-0006).
/// <see cref="Status"/> is the stored text, so an order is readable even in a status the code does not know.
/// A column changed in the write model must be changed here too; <c>ReadRowModelTests</c> compares the two.
/// </summary>
internal sealed class OrderReadRow
{
    public Guid Id { get; init; }

    public Guid CustomerId { get; init; }

    public required string Status { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public decimal TotalAmount { get; init; }

    public required string Currency { get; init; }

    public long Version { get; init; }

    public string? ClosureReason { get; init; }

    public required string ShippingCountry { get; init; }

    public required string ShippingProvince { get; init; }

    public required string ShippingCity { get; init; }

    public required string ShippingStreet { get; init; }

    public required string ShippingPostalCode { get; init; }

    public required string BillingCountry { get; init; }

    public required string BillingProvince { get; init; }

    public required string BillingCity { get; init; }

    public required string BillingStreet { get; init; }

    public required string BillingPostalCode { get; init; }

    public ICollection<OrderItemReadRow> Items { get; init; } = [];
}
