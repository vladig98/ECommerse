namespace ECommerce.Catalog.Services;

public class KafkaMessageConsumer(
    IConsumer<string, ISpecificRecord> consumer,
    IGuidGenerator guidGenerator,
    ILogger<KafkaMessageConsumer> logger) : IMessageConsumer
{
    public void Subscribe(string topic)
    {
        consumer.Subscribe(topic);
    }

    public IntegrationEvent? Consume(CancellationToken token)
    {
        try
        {
            ConsumeResult<string, ISpecificRecord> result = consumer.Consume(token);
            if (result is not { Message.Value: not null })
            {
                return null;
            }

            ISpecificRecord avroMessage = result.Message.Value;
            Guid eventId = GetEventId(result.Message.Headers);

            string eventType = avroMessage.Schema.Name;
            string key = result.Message.Key ?? string.Empty;

            TopicPartitionOffset position = new(result.TopicPartition, result.Offset + 1);
            return new IntegrationEvent(eventId, key, eventType, avroMessage, position);
        }
        catch (ConsumeException cex)
        {
            logger.LogError(cex, "Kafka consume error or Schema Registry deserialization failure.");
            return null;
        }
    }

    public void Commit(TopicPartitionOffset position)
    {
        consumer.Commit([position]);
    }

    public void Dispose()
    {
        consumer.Close();
        GC.SuppressFinalize(this);
    }

    private Guid GetEventId(Headers? headers)
    {
        // V4 instead of V7 to know for sure that it's not a real event Id
        Guid fallbackEventId = guidGenerator.NewV4();

        if (headers is null)
        {
            LogInvalidEventId();
            return fallbackEventId;
        }

        bool eventIdExists = headers.TryGetLastBytes(Constants.KafkaEventIdKey, out byte[]? idBytes);
        if (!eventIdExists)
        {
            LogInvalidEventId();
            return fallbackEventId;
        }

        string eventIdAsString = Encoding.UTF8.GetString(idBytes);
        bool isIdValid = Guid.TryParse(eventIdAsString, out Guid eventId);

        if (!isIdValid)
        {
            LogInvalidEventId();
            return fallbackEventId;
        }

        return eventId;
    }

    private void LogInvalidEventId()
    {
        logger.LogWarning("Message received with a missing or invalid 'eventId'.");
    }
}