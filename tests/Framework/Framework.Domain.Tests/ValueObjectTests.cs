using Framework.Domain.ValueObjects;

namespace Framework.Domain.Tests;

public class ValueObjectTests
{
    private sealed class Money(decimal amount, string currency) : ValueObject
    {
        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return amount;
            yield return currency;
        }
    }

    private sealed class OrderId(Guid value) : Id<Guid>(value);

    [Fact]
    public void Value_objects_with_same_components_are_equal_and_share_hash_code()
    {
        var a = new Money(10m, "USD");
        var b = new Money(10m, "USD");

        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Value_objects_with_different_components_are_not_equal()
    {
        Assert.True(new Money(10m, "USD") != new Money(10m, "EUR"));
    }

    [Fact]
    public void Id_wraps_value_and_compares_by_value()
    {
        var guid = Guid.NewGuid();

        Assert.Equal(new OrderId(guid), new OrderId(guid));
        Assert.Equal(guid.ToString(), new OrderId(guid).ToString());
    }
}
