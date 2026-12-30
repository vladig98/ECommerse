namespace ECommerce.Catalog.BackgroundServices;

public class InventoryConsumerService(
    IServiceProvider serviceProvider,
    IMessageConsumer messageConsumer,
    IGuidGenerator guidGenerator,
    TimeProvider timeProvider,
    ILogger<InventoryConsumerService> logger) : BackgroundService
{
    private const string Topic = "inventory";
    private const int DelayInSeconds = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        messageConsumer.Subscribe(Topic);
        IntegrationEvent? pendingEvent = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                pendingEvent ??= messageConsumer.Consume(stoppingToken);
                await ProcessAsync(pendingEvent, stoppingToken);
                messageConsumer.Commit(pendingEvent.Position);
                pendingEvent = null;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Processing event {EventId} failed, will try again", pendingEvent?.EventId);
                await Task.Delay(TimeSpan.FromSeconds(DelayInSeconds), stoppingToken);
            }
        }
    }

    private async Task ProcessAsync(IntegrationEvent pendingEvent, CancellationToken stoppingToken)
    {
        if (pendingEvent is { Unreadable: null, EventType: not nameof(InventoryLevelChangedAvro) })
        {
            logger.LogDebug("Event is not of type {EventType}", nameof(InventoryLevelChangedAvro));
            return;
        }

        await using AsyncServiceScope scope = serviceProvider.CreateAsyncScope();
        MainDbContext dbContext = scope.ServiceProvider.GetRequiredService<MainDbContext>();

        bool alreadyProcessed = await dbContext.ProcessedEvents
            .AnyAsync(x => x.Id == pendingEvent.EventId, stoppingToken);

        if (alreadyProcessed)
        {
            logger.LogDebug("Skipping duplicate event {EventId}", pendingEvent.EventId);
            return;
        }

        ProcessedEvent processed = pendingEvent.ToProcessedEvent();
        dbContext.ProcessedEvents.Add(processed);

        if (pendingEvent.Unreadable is not null)
        {
            logger.LogWarning("Event {EventId} can't be read: {Error}", pendingEvent.EventId, pendingEvent.Unreadable.Error);
            await AddToDLQ(dbContext, pendingEvent, pendingEvent.Unreadable.Error, stoppingToken);

            return;
        }

        if (pendingEvent.Payload is not InventoryLevelChangedAvro levelChanged)
        {
            logger.LogWarning("Event {EventId} wasn't of type {EventType}", pendingEvent.EventId, nameof(InventoryLevelChangedAvro));
            await AddToDLQ(dbContext, pendingEvent, $"Payload was not of type {nameof(InventoryLevelChangedAvro)}.", stoppingToken);

            return;
        }

        bool isValidStatus = Enum.IsDefined(typeof(StockStatus), levelChanged.Status);
        if (!isValidStatus)
        {
            logger.LogWarning("Event {EventId} has an invalid stock status {Status}", pendingEvent.EventId, levelChanged.Status);
            await AddToDLQ(dbContext, pendingEvent, "Event has an invalid stock status.", stoppingToken);

            return;
        }

        ProductVariant? variant = await dbContext.ProductVariants
                    .FirstOrDefaultAsync(x => x.Id == levelChanged.VariantId, stoppingToken);

        if (variant is null)
        {
            logger.LogWarning("Event {EventId} is for variant {VariantId}, which does not exist", pendingEvent.EventId, levelChanged.VariantId);
            await AddToDLQ(dbContext, pendingEvent, $"Event is for variant {levelChanged.VariantId}, which does not exist.", stoppingToken);

            return;
        }

        StockStatus status = (StockStatus)levelChanged.Status;
        if (variant.StockStatus != status)
        {
            variant.StockStatus = status;
        }

        await dbContext.SaveChangesAsync(stoppingToken);
        logger.LogDebug("Successfully processed and committed event {EventId}", pendingEvent.EventId);
    }

    private async Task AddToDLQ(MainDbContext dbContext, IntegrationEvent pendingEvent, string error, CancellationToken stoppingToken)
    {
        DeadLetterMessage dlqMessage = pendingEvent.ToDeadLetter(guidGenerator.NewV7(), error, timeProvider.GetUtcNow().UtcDateTime);

        dbContext.DeadLetterMessages.Add(dlqMessage);
        await dbContext.SaveChangesAsync(stoppingToken);
    }
}