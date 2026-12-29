namespace ECommerce.Catalog.BackgroundServices;

public class OutboxPublisherService(
    IServiceProvider serviceProvider,
    IMessageProducer messageProducer,
    IGuidGenerator guidGenerator,
    TimeProvider timeProvider,
    ILogger<OutboxPublisherService> logger) : BackgroundService
{
    private const string Topic = "products";
    private const int MaxRetries = 5;
    private const int BatchSize = 100;
    private const int DelayInSeconds = 5;

    private readonly Dictionary<Guid, int> _messageRetries = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Starting Outbox Publisher...");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = serviceProvider.CreateAsyncScope();
                MainDbContext dbContext = scope.ServiceProvider.GetRequiredService<MainDbContext>();

                List<EventMessage> messages = await dbContext.EventMessages
                    .OrderBy(x => x.CreatedAt)
                    .Take(BatchSize)
                    .ToListAsync(stoppingToken);

                if (messages.Count == 0)
                {
                    _messageRetries.Clear();
                    await Task.Delay(TimeSpan.FromSeconds(DelayInSeconds), stoppingToken);
                    continue;
                }

                List<EventMessage> successfullyProcessed = [];
                int backoffDelaySeconds = 0;

                foreach (EventMessage msg in messages)
                {
                    try
                    {
                        await messageProducer.PublishAsync(Topic, msg.Key, msg.ToAvro(), stoppingToken);

                        successfullyProcessed.Add(msg);
                        _ = _messageRetries.Remove(msg.Id);
                    }
                    catch (Exception ex)
                    {
                        int retries = _messageRetries.GetValueOrDefault(msg.Id, 0) + 1;
                        _messageRetries[msg.Id] = retries;

                        if (retries >= MaxRetries)
                        {
                            logger.LogError(ex, "Message {MessageId} failed {Max} times. Moving to DLQ.", msg.Id, MaxRetries);
                            await RouteSingleToDlqAsync(serviceProvider, msg, ex, stoppingToken);

                            successfullyProcessed.Add(msg);
                            _messageRetries.Remove(msg.Id);
                        }
                        else
                        {
                            logger.LogWarning(ex, "Failed to process message {MessageId}. Retry {Count}/{Max}", msg.Id, retries, MaxRetries);
                            backoffDelaySeconds = (int)Math.Pow(2, retries);
                            break;
                        }
                    }
                }

                if (successfullyProcessed.Count > 0)
                {
                    dbContext.EventMessages.RemoveRange(successfullyProcessed);
                    await dbContext.SaveChangesAsync(stoppingToken);
                    logger.LogDebug("Published and cleared {Count} outbox messages.", successfullyProcessed.Count);
                }

                if (backoffDelaySeconds > 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(backoffDelaySeconds), stoppingToken);
                }
            }
            catch (Exception)
            {
                await Task.Delay(TimeSpan.FromSeconds(DelayInSeconds), stoppingToken);
            }
        }
    }

    private async Task RouteSingleToDlqAsync(IServiceProvider sp, EventMessage msg, Exception exception, CancellationToken token)
    {
        await using AsyncServiceScope scope = sp.CreateAsyncScope();
        MainDbContext dbContext = scope.ServiceProvider.GetRequiredService<MainDbContext>();

        dbContext.DeadLetterMessages.Add(msg.ToDeadLetter(guidGenerator.NewV7(), exception.Message, timeProvider.GetUtcNow().UtcDateTime));
        await dbContext.SaveChangesAsync(token);
    }
}
