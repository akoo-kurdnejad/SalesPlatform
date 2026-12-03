using Ordering.Domain.Models.Orders.ValueObjects;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.Domain.Tests.ValueObjects;

public class MoneyTests
{
    [Fact]
    public void Create_normalizes_currency_to_upper_case()
    {
        var money = Money.Create(10m, " irr ");

        Assert.Equal("IRR", money.Currency);
        Assert.Equal(10m, money.Amount);
    }

    [Fact]
    public void Create_rejects_negative_amount() =>
        Assert.Throws<OrderingDomainException>(() => Money.Create(-1m, "IRR"));

    [Theory]
    [InlineData("")]
    [InlineData("RIAL")]
    [InlineData("IR")]
    public void Create_rejects_invalid_currency(string currency) =>
        Assert.Throws<OrderingDomainException>(() => Money.Create(1m, currency));

    [Fact]
    public void Add_with_different_currency_throws()
    {
        var irr = Money.Create(10m, "IRR");
        var usd = Money.Create(10m, "USD");

        Assert.Throws<OrderingDomainException>(() => irr.Add(usd));
    }

    [Fact]
    public void Subtract_below_zero_throws()
    {
        var small = Money.Create(5m, "IRR");
        var big = Money.Create(10m, "IRR");

        Assert.Throws<OrderingDomainException>(() => small.Subtract(big));
    }

    [Fact]
    public void Multiply_scales_amount()
    {
        var result = Money.Create(12.5m, "IRR").Multiply(4);

        Assert.Equal(Money.Create(50m, "IRR"), result);
    }
}
