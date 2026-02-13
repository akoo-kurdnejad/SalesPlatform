namespace Framework.Domain
{
    public interface IAggregateRoot
    {
        IReadOnlyList<DomainEvent> GetUncommittedDomainEvents();

        void RaiseDomainEvents(DomainEvent domainEvent);

        void ClearDomainEvents();
    }
}
