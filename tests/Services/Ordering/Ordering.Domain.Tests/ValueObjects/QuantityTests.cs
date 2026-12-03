using Ordering.Domain.Models.Orders.ValueObjects;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.Domain.Tests.ValueObjects;

public class QuantityTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Create_rejects_non_positive_values(int value) =>
        Assert.Throws<OrderingDomainException>(() => Quantity.Create(value));

    [Fact]
    public void Add_sums_values()
    {
        var result = Quantity.Create(2).Add(Quantity.Create(3));

        Assert.Equal(5, result.Value);
    }

    [Fact]
    public void Subtract_to_zero_throws() =>
        Assert.Throws<OrderingDomainException>(() => Quantity.Create(2).Subtract(Quantity.Create(2)));
}
