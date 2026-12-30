namespace ECommerce.Catalog.Services.Interfaces;

public interface IMessageConsumer : IDisposable
{
    void Subscribe(string topic);

    /// <summary>
    /// Waits for the next message. If it is broken, the event has no payload and <see cref="IntegrationEvent.Unreadable"/> is set.
    /// </summary>
    IntegrationEvent Consume(CancellationToken token);

    void Commit(TopicPartitionOffset position);
}
