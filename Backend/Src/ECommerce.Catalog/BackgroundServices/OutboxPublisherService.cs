namespace ECommerce.Catalog.BackgroundServices;

public class OutboxPublisherService(
    IServiceProvider serviceProvider,
    IMessageProducer messageProducer,
    IGuidGenerator guidGenerator,
    TimeProvider timeProvider,
    ILogger<OutboxPublisherService> logger) : BackgroundService
{
    private const string Topic = "products";
    private const int BatchSize = 100;
    private const int DelayInSeconds = 5;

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
                    await Task.Delay(TimeSpan.FromSeconds(DelayInSeconds), stoppingToken);
                    continue;
                }

                List<EventMessage> successfullyProcessed = [];
                List<DeadLetterMessage> deadLetters = [];

                int backoffDelaySeconds = 0;

                foreach (EventMessage msg in messages)
                {
                    ISpecificRecord? avroData = null;

                    try
                    {
                        avroData = msg.ToAvro();
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Message {MessageId} failed. Moving to DLQ.", msg.Id);
                        DeadLetterMessage deadLetter = msg.ToDeadLetter(guidGenerator.NewV7(), ex.Message, timeProvider.GetUtcNow().UtcDateTime);

                        deadLetters.Add(deadLetter);
                        successfullyProcessed.Add(msg);
                    }

                    if (avroData is null)
                    {
                        continue;
                    }

                    try
                    {
                        await messageProducer.PublishAsync(Topic, msg.Key, avroData, msg.Id, stoppingToken);

                        successfullyProcessed.Add(msg);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Publishing event {MessageId} failed", msg.Id);
                        backoffDelaySeconds = DelayInSeconds;
                        break;
                    }
                }

                if (successfullyProcessed is { Count: > 0 } || deadLetters is { Count: > 0 })
                {
                    dbContext.EventMessages.RemoveRange(successfullyProcessed);
                    dbContext.DeadLetterMessages.AddRange(deadLetters);

                    await dbContext.SaveChangesAsync(CancellationToken.None);
                    logger.LogDebug("Published and cleared {Count} outbox messages.", successfullyProcessed.Count);
                    logger.LogDebug("Published and added {Count} dead letter messages.", deadLetters.Count);
                }

                if (backoffDelaySeconds > 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(backoffDelaySeconds), stoppingToken);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "The events couldn't be published");
                await Task.Delay(TimeSpan.FromSeconds(DelayInSeconds), stoppingToken);
            }
        }
    }
}
