namespace ECommerce.Catalog.Services;

public class KafkaMessageConsumer(
    IConsumer<string, ISpecificRecord> consumer,
    IGuidGenerator guidGenerator,
    ILogger<KafkaMessageConsumer> logger) : IMessageConsumer
{
    private const string UnknownEventType = "Unknown";

    public void Subscribe(string topic)
    {
        consumer.Subscribe(topic);
    }

    public IntegrationEvent Consume(CancellationToken token)
    {
        try
        {
            ConsumeResult<string, ISpecificRecord> result = consumer.Consume(token);
            ISpecificRecord? payload = result.Message.Value;

            return new IntegrationEvent(
                GetEventId(result.Message.Headers),
                result.Message.Key ?? string.Empty,
                payload?.Schema.Name ?? UnknownEventType,
                payload,
                GetNextPosition(result.TopicPartitionOffset),
                payload is null ? new UnreadableMessage(null, "The message is empty.") : null);
        }
        catch (ConsumeException ex) when (ex.InnerException is InvalidDataException)
        {
            ConsumeResult<byte[], byte[]> record = ex.ConsumerRecord;

            // PostgreSQL can't store the character 0, and a broken message may contain it
            string key = Encoding.UTF8.GetString(record.Message.Key ?? []).Replace("\0", string.Empty, StringComparison.Ordinal);

            return new IntegrationEvent(
                GetEventId(record.Message.Headers),
                key,
                UnknownEventType,
                null,
                GetNextPosition(record.TopicPartitionOffset),
                new UnreadableMessage(record.Message.Value, ex.InnerException.Message));
        }
        catch (ConsumeException ex) when (ex.Error.Code == ErrorCode.Local_ValueDeserialization)
        {
            // The schema registry is down. Kafka already moved on, so go back to read the same message again
            consumer.Seek(ex.ConsumerRecord.TopicPartitionOffset);
            throw;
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

    // Kafka continues at the committed position, so it has to be the one after the message
    private static TopicPartitionOffset GetNextPosition(TopicPartitionOffset current)
    {
        return new TopicPartitionOffset(current.TopicPartition, current.Offset + 1);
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