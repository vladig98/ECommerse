namespace ECommerce.Catalog.Events;

public sealed record class IntegrationEvent
(
    Guid EventId,
    string Key,
    string EventType,
    ISpecificRecord? Payload,
    TopicPartitionOffset Position,
    UnreadableMessage? Unreadable = null
);
