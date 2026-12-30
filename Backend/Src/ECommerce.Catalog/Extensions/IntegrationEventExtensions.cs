namespace ECommerce.Catalog.Extensions;

public static class IntegrationEventExtensions
{
    extension(IntegrationEvent integrationEvent)
    {
        public ProcessedEvent ToProcessedEvent()
        {
            return new ProcessedEvent()
            {
                Id = integrationEvent.EventId
            };
        }

        public DeadLetterMessage ToDeadLetter(Guid id, string error, DateTime failedAt)
        {
            return new DeadLetterMessage()
            {
                Id = id,
                OriginalMessageId = integrationEvent.EventId,
                Source = "InventoryConsumer",
                EventType = integrationEvent.EventType,
                Payload = JsonSerializer.Serialize(integrationEvent.Payload ?? (object?)integrationEvent.Unreadable),
                ErrorReason = error,
                FailedAt = failedAt,
                Key = integrationEvent.Key
            };
        }
    }
}
