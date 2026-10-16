using Framework.Domain.Events;

namespace Framework.Domain.Entities
{
    public abstract class AggregateRoot<TId> : Entity<TId>, IAggregateRoot where TId : notnull
    {
        private readonly List<IDomainEvent> _domainEvents = [];

        protected AggregateRoot()
        {
        }

        protected AggregateRoot(TId id) : base(id)
        {
        }

        IReadOnlyCollection<IDomainEvent> IAggregateRoot.DomainEvents =>
            _domainEvents.AsReadOnly();

        protected void RaiseDomainEvent(IDomainEvent domainEvent)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            _domainEvents.Add(domainEvent);
        }

        void IAggregateRoot.ClearDomainEvents()
        {
            _domainEvents.Clear();
        }
    }

    //public class AggregateRoot<T> : Entity<T>, IAggregateRoot
    //{
    //    private List<DomainEvent> _uncommittedDomainEvents;
    //    protected AggregateRoot()
    //    {
    //        this._uncommittedDomainEvents = new List<DomainEvent>();
    //    }

    //    public IReadOnlyList<DomainEvent> GetUncommittedDomainEvents()
    //        => _uncommittedDomainEvents.AsReadOnly();

    //    public void RaiseDomainEvents(DomainEvent domainEvent)
    //        => _uncommittedDomainEvents.Add(domainEvent);

    //    public void ClearDomainEvents()
    //        => _uncommittedDomainEvents.Clear();

    //}
}
