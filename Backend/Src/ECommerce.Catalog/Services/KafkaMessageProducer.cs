namespace ECommerce.Catalog.Services;

public class KafkaMessageProducer(
    IProducer<string, 
    ISpecificRecord> producer,
    TimeProvider timeProvider) : IMessageProducer, IDisposable
{
    private readonly IProducer<string, ISpecificRecord> _producer = producer;
    private const string eventIdKey = "eventId";

    public async Task PublishAsync<T>(string topic, string key, T message, Guid id, CancellationToken token) where T : ISpecificRecord
    {
        Message<string, ISpecificRecord> kafkaMessage = new()
        {
            Key = key,
            Value = message,
            Timestamp = new Timestamp(timeProvider.GetUtcNow().UtcDateTime),
            Headers = [new Header(eventIdKey, Encoding.UTF8.GetBytes(id.ToString()))]
        };

        await _producer.ProduceAsync(topic, kafkaMessage, token);
    }

    public void Dispose()
    {
        _producer.Dispose();
        GC.SuppressFinalize(this);
    }
}