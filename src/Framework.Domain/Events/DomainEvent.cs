namespace Framework.Domain.Events
{
    public abstract record DomainEvent : IDomainEvent
    {
        public Guid EventId { get; }

        public DateTimeOffset OccurredOnUtc { get; }

        protected DomainEvent(Guid? eventId = null,DateTimeOffset? occurredOnUtc = null)
        {
            EventId = eventId ?? Guid.NewGuid();
            OccurredOnUtc =occurredOnUtc ?? DateTimeOffset.UtcNow;
        }
    }
}
