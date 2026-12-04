using Framework.Domain.Entities;

namespace Framework.Domain.Tests;

public class EntityTests
{
    private sealed class Order : Entity<Guid>
    {
        public Order() { }

        public Order(Guid id) : base(id) { }
    }

    private sealed class Invoice : Entity<Guid>
    {
        public Invoice(Guid id) : base(id) { }
    }

    [Fact]
    public void Entities_with_same_type_and_id_are_equal()
    {
        var id = Guid.NewGuid();

        Assert.Equal(new Order(id), new Order(id));
        Assert.True(new Order(id) == new Order(id));
    }

    [Fact]
    public void Entities_of_different_types_with_same_id_are_not_equal()
    {
        var id = Guid.NewGuid();

        Assert.NotEqual<object>(new Order(id), new Invoice(id));
    }

    [Fact]
    public void Transient_entities_are_only_equal_to_themselves()
    {
        var a = new Order();
        var b = new Order();

        Assert.NotEqual(a, b);
        Assert.Equal(a, a);
    }
}
