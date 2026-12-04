namespace Framework.Domain.Events
{
    public abstract record DomainEvent : IDomainEvent
    {
        public Guid EventId { get; }
        public DateTimeOffset OccurredOnUtc { get; }
        public virtual int Version { get; init; }
        public long SequenceNumber { get; init; }

        protected DomainEvent(Guid? eventId = null, DateTimeOffset? occurredOnUtc = null, int version = 1, long sequenceNumber = 0)
        {
            this.EventId = eventId ?? Guid.NewGuid();
            this.OccurredOnUtc = occurredOnUtc ?? DateTimeOffset.UtcNow;
            this.Version = version;
            this.SequenceNumber = sequenceNumber;
        }
    }
}
