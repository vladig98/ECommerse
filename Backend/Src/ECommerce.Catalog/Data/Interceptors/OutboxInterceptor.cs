namespace ECommerce.Catalog.Data.Interceptors;

public class OutboxInterceptor(
    TimeProvider timeProvider,
    IGuidGenerator guidGenerator) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        DbContext? context = eventData.Context;
        if (context is null)
        {
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        List<EventMessage> outboxMessages = [];

        foreach (EntityEntry<BaseModel> entry in context.ChangeTracker.Entries<BaseModel>())
        {
            if (entry.Entity is Product product)
            {
                EventMessage? message = GetMessage(entry, product);
                if (message is not null)
                {
                    outboxMessages.Add(message);
                }
            }
            else if (entry.Entity is ProductVariant variant && entry.State == EntityState.Modified)
            {
                decimal originalPrice = entry.OriginalValues.GetValue<decimal>(nameof(ProductVariant.BasePrice));
                decimal currentPrice = entry.CurrentValues.GetValue<decimal>(nameof(ProductVariant.BasePrice));

                if (originalPrice != currentPrice)
                {
                    outboxMessages.Add(CreateEventMessage(variant.ProductId, nameof(ProductPriceChanged), variant.ToPriceChangeEventData()));
                }
            }
        }

        if (outboxMessages.Count > 0)
        {
            context.Set<EventMessage>().AddRange(outboxMessages);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private EventMessage? GetMessage(EntityEntry<BaseModel> entry, Product product)
    {
        return entry.State switch
        {
            EntityState.Added => CreateEventMessage(product.Id, nameof(ProductCreated), product.ToEventData()),
            EntityState.Modified => CreateEventMessage(product.Id, nameof(ProductUpdated), product.ToEventDataUpdate()),
            EntityState.Deleted => CreateEventMessage(product.Id, nameof(ProductDeleted), product.ToEventDataDelete()),
            _ => null
        };
    }

    private EventMessage CreateEventMessage<T>(Guid aggregateId, string eventType, T payload)
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        return new EventMessage
        {
            Id = guidGenerator.NewV7(),
            Key = aggregateId.ToString(),
            EventType = eventType,
            Value = JsonSerializer.Serialize(payload),
            CreatedAt = now,
            UpdatedAt = now,
            Version = guidGenerator.NewV4()
        };
    }
}
