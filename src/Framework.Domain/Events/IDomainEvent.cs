namespace Framework.Domain.Events
{
    public interface IDomainEvent
    {
        Guid EventId { get; }
        DateTimeOffset OccurredOnUtc { get; }
        int Version { get; }
        long SequenceNumber { get; }
    }
}
