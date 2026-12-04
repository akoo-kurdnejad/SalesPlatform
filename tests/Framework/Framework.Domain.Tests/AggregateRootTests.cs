using Framework.Domain.Entities;
using Framework.Domain.Events;

namespace Framework.Domain.Tests;

public class AggregateRootTests
{
    private sealed record OrderPlaced : DomainEvent;

    private sealed class Order : AggregateRoot<Guid>
    {
        public Order(Guid id) : base(id) { }

        public void Place() => RaiseDomainEvent(new OrderPlaced());

        public void RestoreSequence(long sequenceNumber) => SetSequenceNumber(sequenceNumber);
    }

    [Fact]
    public void Raised_events_get_increasing_sequence_numbers()
    {
        var order = new Order(Guid.NewGuid());

        order.Place();
        order.Place();

        var events = ((IAggregateRoot)order).DomainEvents.ToList();
        Assert.Equal([1L, 2L], events.Select(e => e.SequenceNumber));
        Assert.Equal(2, order.SequenceNumber);
    }

    [Fact]
    public void Sequence_continues_from_restored_value()
    {
        var order = new Order(Guid.NewGuid());
        order.RestoreSequence(41);

        order.Place();

        Assert.Equal(42, ((IAggregateRoot)order).DomainEvents.Single().SequenceNumber);
    }

    [Fact]
    public void Negative_sequence_number_is_rejected()
    {
        var order = new Order(Guid.NewGuid());

        Assert.Throws<ArgumentOutOfRangeException>(() => order.RestoreSequence(-1));
    }

    [Fact]
    public void Clearing_events_keeps_sequence_number()
    {
        var order = new Order(Guid.NewGuid());
        IAggregateRoot root = order;
        order.Place();

        root.ClearDomainEvents();

        Assert.Empty(root.DomainEvents);
        Assert.Equal(1, order.SequenceNumber);
    }
}
