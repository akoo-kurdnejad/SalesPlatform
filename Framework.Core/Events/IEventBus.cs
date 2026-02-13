namespace Framework.Core.Events
{
    public interface IEventBus
    {
        Task Publish<T>(T @event) where T : IEvent;
    }
}
