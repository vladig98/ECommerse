namespace ECommerce.Catalog.Services;

public class KafkaMessageProducer(IProducer<string, ISpecificRecord> producer) : IMessageProducer
{
    public async Task PublishAsync<T>(string topic, string key, T message, Guid id, CancellationToken token) where T : ISpecificRecord
    {
        Message<string, ISpecificRecord> kafkaMessage = new()
        {
            Key = key,
            Value = message,
            Headers = [new Header(Constants.KafkaEventIdKey, Encoding.UTF8.GetBytes(id.ToString()))]
        };

        await producer.ProduceAsync(topic, kafkaMessage, token);
    }
}