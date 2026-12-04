using Framework.Domain.Events;

namespace Framework.Domain.Entities
{
    public interface IAggregateRoot
    {
        //IReadOnlyList<DomainEvent> GetUncommittedDomainEvents();

        //void RaiseDomainEvents(DomainEvent domainEvent);

        IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

        void ClearDomainEvents();
    }
}
