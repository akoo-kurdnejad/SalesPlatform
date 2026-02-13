namespace Framework.Domain
{
    public class AggregateRoot<T> : Entity<T>, IAggregateRoot
    {
        private List<DomainEvent> _uncommittedDomainEvents;
        protected AggregateRoot()
        {
            this._uncommittedDomainEvents = new List<DomainEvent>();
        }

        public IReadOnlyList<DomainEvent> GetUncommittedDomainEvents()
            => _uncommittedDomainEvents.AsReadOnly();

        public void RaiseDomainEvents(DomainEvent domainEvent)
            => _uncommittedDomainEvents.Add(domainEvent);

        public void ClearDomainEvents()
            => _uncommittedDomainEvents.Clear();

    }
}
