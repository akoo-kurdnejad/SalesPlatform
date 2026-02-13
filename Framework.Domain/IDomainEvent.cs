namespace Framework.Domain
{
    public interface IDomainEvent
    {
        Guid EventId { get; }
        DateTime PublishDateTime {  get; }
    }
}
