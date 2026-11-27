using Framework.Domain.Events;

namespace Framework.Domain.Entities
{
    public abstract class AggregateRoot<TId> : Entity<TId>, IAggregateRoot where TId : notnull
    {
        private readonly List<IDomainEvent> _domainEvents = [];
        private long _sequenceNumber;

        public long SequenceNumber => _sequenceNumber;

        protected AggregateRoot()
        {
        }

        protected AggregateRoot(TId id) : base(id)
        {
        }

        IReadOnlyCollection<IDomainEvent> IAggregateRoot.DomainEvents =>
            _domainEvents.AsReadOnly();

        protected void SetSequenceNumber(long sequenceNumber)
        {
            if (sequenceNumber < 0)
                throw new ArgumentOutOfRangeException(nameof(sequenceNumber));

            _sequenceNumber = sequenceNumber;
        }

        protected void RaiseDomainEvent(DomainEvent domainEvent)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);

            _sequenceNumber++;
            var sequencedEvent = domainEvent with { SequenceNumber = _sequenceNumber };
            _domainEvents.Add(sequencedEvent);
        }

        void IAggregateRoot.ClearDomainEvents()
        {
            _domainEvents.Clear();
        }
    }
}