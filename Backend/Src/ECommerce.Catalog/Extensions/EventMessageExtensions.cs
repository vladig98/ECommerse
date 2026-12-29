namespace ECommerce.Catalog.Extensions;

public static class EventMessageExtensions
{
    extension(EventMessage message)
    {
        /// <summary>
        /// Reads the stored event and maps it to the type that is sent to Kafka.
        /// </summary>
        /// <exception cref="InvalidOperationException">The event type is unknown, or the event is empty.</exception>
        /// <exception cref="JsonException">The event is not valid JSON for its type.</exception>
        public ISpecificRecord ToAvro()
        {
            return message.EventType switch
            {
                nameof(ProductCreated) => message.Deserialize<ProductCreated>().ToAvro(),
                nameof(ProductUpdated) => message.Deserialize<ProductUpdated>().ToAvro(),
                nameof(ProductDeleted) => message.Deserialize<ProductDeleted>().ToAvro(),
                nameof(ProductPriceChanged) => message.Deserialize<ProductPriceChanged>().ToAvro(),
                _ => throw new InvalidOperationException($"Unknown event type: {message.EventType}")
            };
        }

        public DeadLetterMessage ToDeadLetter(Guid id, string error, DateTime failedAt)
        {
            return new DeadLetterMessage
            {
                Id = id,
                OriginalMessageId = message.Id,
                Source = "OutboxPublisher",
                Key = message.Key,
                EventType = message.EventType,
                Payload = message.Value,
                ErrorReason = error,
                FailedAt = failedAt
            };
        }

        private T Deserialize<T>() =>
            JsonSerializer.Deserialize<T>(message.Value)
                ?? throw new InvalidOperationException($"Failed to deserialize {typeof(T).Name}.");
    }
}