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

    // Any number works, but every instance must use the same one and nothing else may use it
    private const long LockId = 7_301_001;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Starting Outbox Publisher...");

        while (!stoppingToken.IsCancellationRequested)
        {
            bool checkAgainNow = false;

            try
            {
                checkAgainNow = await PublishBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "The events couldn't be published");
            }

            // The transaction has ended by now, so waiting here doesn't hold the lock
            if (!checkAgainNow)
            {
                await Task.Delay(TimeSpan.FromSeconds(DelayInSeconds), stoppingToken);
            }
        }
    }

    // Returns true when a batch was sent and there may be more events waiting
    private async Task<bool> PublishBatchAsync(CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = serviceProvider.CreateAsyncScope();
        MainDbContext dbContext = scope.ServiceProvider.GetRequiredService<MainDbContext>();
        await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(stoppingToken);

        // Only one instance can hold the lock. PostgreSQL releases it when the transaction ends, even after a crash
        bool hasLock = await dbContext.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockId}) AS \"Value\"")
            .SingleAsync(stoppingToken);

        if (!hasLock)
        {
            return false;
        }

        List<EventMessage> messages = await dbContext.EventMessages
            .OrderBy(x => x.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(stoppingToken);

        if (messages.Count == 0)
        {
            return false;
        }

        List<EventMessage> successfullyProcessed = [];
        List<DeadLetterMessage> deadLetters = [];
        bool publishFailed = false;

        foreach (EventMessage msg in messages)
        {
            ISpecificRecord avroData;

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
                publishFailed = true;
                break;
            }
        }

        // The events are already sent, so removing them must finish even when the app is stopping
        dbContext.EventMessages.RemoveRange(successfullyProcessed);
        dbContext.DeadLetterMessages.AddRange(deadLetters);
        await dbContext.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);

        logger.LogDebug("Published and cleared {Count} outbox messages.", successfullyProcessed.Count - deadLetters.Count);
        logger.LogDebug("Moved {Count} outbox messages to the dead letters.", deadLetters.Count);

        return !publishFailed;
    }
}
