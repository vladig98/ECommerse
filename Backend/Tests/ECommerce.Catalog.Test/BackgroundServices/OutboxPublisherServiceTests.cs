namespace ECommerce.Catalog.Test.BackgroundServices;

// The publisher uses a PostgreSQL lock, which the in-memory database doesn't have
[Collection<PostgresCollection>]
public sealed class OutboxPublisherServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly Mock<IMessageProducer> _producerMock = new();
    private readonly TestLogger<OutboxPublisherService> _logger = new();
    private readonly List<IDisposable> _disposables = [];
    private MainDbContext _dbContext = null!;
    private OutboxPublisherService _service = null!;

    public async ValueTask InitializeAsync()
    {
        _dbContext = await postgres.CreateEmptyDatabaseAsync();
        _service = CreateService(_producerMock.Object, postgres.CreateContext);
    }

    public async ValueTask DisposeAsync()
    {
        _disposables.ForEach(x => x.Dispose());
        await _dbContext.DisposeAsync();
    }

    [Fact]
    public async Task ExecuteAsyncSuccessfullyPublishesAndRemovesMessages()
    {
        // Arrange
        Guid productId = Guid.NewGuid();
        Guid messageId = Guid.NewGuid();
        var dummyEvent = new ProductCreated(productId, "Test Product", "test-product", null, null, true, null, [], []);
        string validJson = JsonSerializer.Serialize(dummyEvent);

        _dbContext.EventMessages.Add(new EventMessage
        {
            Id = messageId,
            Key = "key1",
            EventType = nameof(ProductCreated),
            Value = validJson
        });
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        _producerMock.Setup(x => x.PublishAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ISpecificRecord>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        using CancellationTokenSource cts = new();

        // Act
        await _service.StartAsync(cts.Token);
        await WaitUntilAsync(() => _producerMock.Invocations.Count > 0);
        await cts.CancelAsync(); // Signal the loop to stop

        // Suppress expected cancellation exceptions during teardown
        await _service.StopAsync(CancellationToken.None);

        // Assert
        // 1. Verify MessageProducer was invoked with the correct generic parameters and Avro mapping
        _producerMock.Verify(x => x.PublishAsync("products", "key1", It.Is<ISpecificRecord>(e =>
            e is ProductCreatedAvro &&
            ((ProductCreatedAvro)e).Title == "Test Product" &&
            ((ProductCreatedAvro)e).Id == productId), messageId, It.IsAny<CancellationToken>()), Times.Once);

        // 2. Verify the database was cleaned up
        int remainingMessages = await _dbContext.EventMessages.CountAsync(CancellationToken.None);
        Assert.Equal(0, remainingMessages);
    }

    [Fact]
    public async Task ExecuteAsyncDelaysWhenNoMessagesFound()
    {
        // Arrange (Empty Database)
        using CancellationTokenSource cts = new();

        // Act
        await _service.StartAsync(cts.Token);
        await Task.Delay(100, CancellationToken.None);
        await cts.CancelAsync();
        await _service.StopAsync(CancellationToken.None);

        // Assert
        _producerMock.Verify(x => x.PublishAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ISpecificRecord>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsyncCatchesExceptionsAndLogsError()
    {
        // Arrange
        var dummyEvent = new ProductCreated(Guid.NewGuid(), "Test Product", "test-product", null, null, true, null, [], []);
        string validJson = JsonSerializer.Serialize(dummyEvent);

        _dbContext.EventMessages.Add(new EventMessage
        {
            Id = Guid.NewGuid(),
            Key = "key1",
            EventType = nameof(ProductCreated),
            Value = validJson
        });
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Simulate a Kafka outage
        _producerMock.Setup(x => x.PublishAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ISpecificRecord>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("Kafka Broker Down"));

        using CancellationTokenSource cts = new();

        // Act
        await _service.StartAsync(cts.Token);
        await WaitUntilAsync(() => _logger.Entries.Any(x => x.Level == LogLevel.Error));
        await cts.CancelAsync();
        await _service.StopAsync(CancellationToken.None);

        // Assert
        // Verify the error was caught and logged (meaning the service didn't crash)
        Assert.Contains(_logger.Entries, x => x is { Level: LogLevel.Error, Exception: TimeoutException });

        // Verify the message was NOT deleted from the database
        int remainingMessages = await _dbContext.EventMessages.CountAsync(CancellationToken.None);
        Assert.Equal(1, remainingMessages);
    }

    // Sending a later event first would let an old version of the product win
    [Fact]
    public async Task KafkaOutageKeepsEventsAndTheirOrder()
    {
        await AddEventsAsync("first", "second", "third");
        ConcurrentQueue<string> attempts = SetupPublish(_ => throw new KafkaException(ErrorCode.Local_AllBrokersDown));

        await _service.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => !attempts.IsEmpty);
        await Task.Delay(300, CancellationToken.None); // Long enough to see a loop that doesn't wait before it tries again
        await _service.StopAsync(CancellationToken.None);

        Assert.Equal(["first"], attempts);
        Guid failedId = await _dbContext.EventMessages.Where(x => x.Key == "first").Select(x => x.Id).SingleAsync(CancellationToken.None);
        Assert.Contains(_logger.Entries, x => x.Level == LogLevel.Error && x.Message.Contains($"{failedId}", StringComparison.Ordinal));
        Assert.Equal(3, await _dbContext.EventMessages.CountAsync(CancellationToken.None));
        Assert.Equal(0, await _dbContext.DeadLetterMessages.CountAsync(CancellationToken.None));
    }

    // A broken event can never be sent, so it must not hold up the others
    [Fact]
    public async Task BrokenEventMovesToDeadLettersAndOthersAreSent()
    {
        await AddEventsAsync("first", "broken", "third");
        EventMessage broken = await _dbContext.EventMessages.SingleAsync(x => x.Key == "broken", CancellationToken.None);
        broken.Value = "[]"; // Valid JSON, but not a product
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        ConcurrentQueue<string> attempts = SetupPublish(_ => Task.CompletedTask);

        await _service.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => attempts.Contains("third"));
        await _service.StopAsync(CancellationToken.None);

        Assert.Equal(["first", "third"], attempts);
        Assert.Equal(0, await _dbContext.EventMessages.CountAsync(CancellationToken.None));
        DeadLetterMessage deadLetter = await _dbContext.DeadLetterMessages.SingleAsync(CancellationToken.None);
        Assert.Equal((broken.Id, "broken", "[]"), (deadLetter.OriginalMessageId, deadLetter.Key, deadLetter.Payload));
    }

    [Fact]
    public async Task StoppingWhilePublishingKeepsOnlyUnsentEvents()
    {
        await AddEventsAsync("first", "second", "third");
        ConcurrentQueue<string> attempts = SetupPublish(async (key, token) =>
        {
            if (key == "second")
            {
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        await _service.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => attempts.Contains("second"));
        await _service.StopAsync(CancellationToken.None);

        Assert.Equal(["second", "third"], await _dbContext.EventMessages.OrderBy(x => x.CreatedAt).Select(x => x.Key).ToListAsync(CancellationToken.None));
        Assert.Equal(["first", "second"], attempts);
        Assert.DoesNotContain(_logger.Entries, x => x.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task StoppingWithoutEventsLogsNoError()
    {
        await _service.StartAsync(CancellationToken.None);
        await Task.Delay(100, CancellationToken.None);
        await _service.StopAsync(CancellationToken.None);

        Assert.DoesNotContain(_logger.Entries, x => x.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task DatabaseFailureIsLogged()
    {
        OutboxPublisherService service = CreateService(_producerMock.Object, () => throw new TimeoutException("Database down"));

        await service.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => _logger.Entries.Any(x => x is { Level: LogLevel.Error, Exception: TimeoutException }));
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task OnlyOneInstancePublishesAndAnotherTakesOver()
    {
        await AddEventsAsync("first", "second");
        ConcurrentQueue<string> attempts = SetupPublish((_, token) => Task.Delay(Timeout.Infinite, token));
        await _service.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => !attempts.IsEmpty);

        // The first instance is still sending, so the second one must leave the events alone
        Mock<IMessageProducer> otherProducer = new();
        OutboxPublisherService waiting = CreateService(otherProducer.Object, postgres.CreateContext);
        await waiting.StartAsync(CancellationToken.None);
        await Task.Delay(500, CancellationToken.None);
        await waiting.StopAsync(CancellationToken.None);
        Assert.Empty(otherProducer.Invocations);

        // Once the first instance stops, the lock is free
        await _service.StopAsync(CancellationToken.None);
        OutboxPublisherService next = CreateService(otherProducer.Object, postgres.CreateContext);
        await next.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => otherProducer.Invocations.Count >= 2);
        await next.StopAsync(CancellationToken.None);

        Assert.Equal(["first", "second"], otherProducer.Invocations.Select(x => x.Arguments[1]));
        Assert.Equal(0, await _dbContext.EventMessages.CountAsync(CancellationToken.None));
        Assert.DoesNotContain(_logger.Entries, x => x.Level >= LogLevel.Warning);
    }

    private OutboxPublisherService CreateService(IMessageProducer producer, Func<MainDbContext> createContext)
    {
        ServiceProvider services = new ServiceCollection().AddScoped(_ => createContext()).BuildServiceProvider();
        OutboxPublisherService service = new(services, producer, new GuidGenerator(), TimeProvider.System, _logger);
        _disposables.AddRange([service, services]);

        return service;
    }

    private async Task AddEventsAsync(params string[] keys)
    {
        // Saved one by one, so that each gets a later CreatedAt than the one before
        foreach (string key in keys)
        {
            _dbContext.EventMessages.Add(new EventMessage
            {
                Key = key,
                EventType = nameof(ProductDeleted),
                Value = JsonSerializer.Serialize(new ProductDeleted(Guid.NewGuid()))
            });
            await _dbContext.SaveChangesAsync(CancellationToken.None);
        }
    }

    private ConcurrentQueue<string> SetupPublish(Func<string, CancellationToken, Task> publish)
    {
        ConcurrentQueue<string> attempts = [];

        _producerMock.Setup(x => x.PublishAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ISpecificRecord>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, string key, ISpecificRecord _, Guid _, CancellationToken token) =>
            {
                attempts.Enqueue(key);
                await publish(key, token);
            });

        return attempts;
    }

    private ConcurrentQueue<string> SetupPublish(Func<string, Task> publish) => SetupPublish((key, _) => publish(key));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));

        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }
}
