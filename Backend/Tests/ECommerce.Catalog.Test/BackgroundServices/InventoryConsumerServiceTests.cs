namespace ECommerce.Catalog.Test.BackgroundServices;

[Collection<PostgresCollection>]
public sealed class InventoryConsumerServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly Mock<IMessageConsumer> _consumerMock = new();
    private readonly TestLogger<InventoryConsumerService> _logger = new();
    private readonly ConcurrentQueue<IntegrationEvent> _events = [];
    private readonly ProductVariant _variant = new() { Sku = "SKU-1", BasePrice = 10, StockStatus = StockStatus.InStock };

    private MainDbContext _dbContext = null!;
    private ServiceProvider _services = null!;
    private InventoryConsumerService _service = null!;
    private volatile int _databaseFailures;

    public async ValueTask InitializeAsync()
    {
        _dbContext = await postgres.CreateEmptyDatabaseAsync();
        _dbContext.Products.Add(new Product { Title = "Laptop", Slug = "laptop", Category = new Category { Name = "Laptops", Slug = "laptops" }, Variants = [_variant] });
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Like the real consumer, it waits for the next event until the app stops
        _consumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>())).Returns((CancellationToken token) =>
        {
            if (_events.TryDequeue(out IntegrationEvent? next))
            {
                return next;
            }

            token.WaitHandle.WaitOne();
            throw new OperationCanceledException(token);
        });

        _services = new ServiceCollection().AddScoped(_ => CreateContext()).BuildServiceProvider();
        _service = new InventoryConsumerService(_services, _consumerMock.Object, new GuidGenerator(), TimeProvider.System, _logger);
    }

    public async ValueTask DisposeAsync()
    {
        _service.Dispose();
        await _services.DisposeAsync();
        await _dbContext.DisposeAsync();
    }

    [Fact]
    public async Task StockChangeIsSavedAndCommitted()
    {
        IntegrationEvent stockChanged = StockChanged(1, StockStatus.OutOfStock);

        await RunUntilCommittedAsync(stockChanged);

        Assert.Equal(StockStatus.OutOfStock, await GetStockStatusAsync());
        Assert.True(await _dbContext.ProcessedEvents.AnyAsync(x => x.Id == stockChanged.EventId, CancellationToken.None));
    }

    [Fact]
    public async Task DuplicateIsCommittedWithoutChangingStock()
    {
        IntegrationEvent soldOut = StockChanged(1, StockStatus.OutOfStock);
        IntegrationEvent restocked = StockChanged(2, StockStatus.InStock);

        // An old event that arrives again must not overwrite the newer stock
        await RunUntilCommittedAsync(soldOut, restocked, soldOut with { Position = Position(3) });

        Assert.Equal(StockStatus.InStock, await GetStockStatusAsync());
    }

    [Fact]
    public async Task OtherEventTypesAreCommittedAndIgnored()
    {
        IntegrationEvent other = new(Guid.NewGuid(), "key", nameof(ProductDeletedAvro), new ProductDeletedAvro(), Position(1));

        await RunUntilCommittedAsync(other);

        Assert.Equal(0, await _dbContext.ProcessedEvents.CountAsync(CancellationToken.None));
        Assert.Equal(0, await _dbContext.DeadLetterMessages.CountAsync(CancellationToken.None));
    }

    // It can never be processed, so it must not hold up the others
    [Fact]
    public async Task WrongPayloadMovesToDeadLetters()
    {
        IntegrationEvent broken = new(Guid.NewGuid(), "key", nameof(InventoryLevelChangedAvro), new ProductDeletedAvro { Id = Guid.NewGuid() }, Position(1));

        await RunUntilCommittedAsync(broken, StockChanged(2, StockStatus.LowStock));

        DeadLetterMessage deadLetter = await _dbContext.DeadLetterMessages.SingleAsync(CancellationToken.None);
        Assert.Equal((broken.EventId, "key", "InventoryConsumer"), (deadLetter.OriginalMessageId, deadLetter.Key, deadLetter.Source));
        Assert.Equal(DateTime.UtcNow, deadLetter.FailedAt, TimeSpan.FromMinutes(1));
        Assert.Equal(StockStatus.LowStock, await GetStockStatusAsync());
        VerifyCommitted(1, 2);
    }

    [Fact]
    public async Task InvalidStatusMovesToDeadLetters()
    {
        IntegrationEvent invalid = StockChanged(1, (StockStatus)99);

        await RunUntilCommittedAsync(invalid);

        Assert.Equal(StockStatus.InStock, await GetStockStatusAsync());
        AssertWarning($"{invalid.EventId}", "99");
        await AssertDeadLetterAsync(invalid, "\"Status\": 99");
    }

    [Fact]
    public async Task UnknownVariantMovesToDeadLetters()
    {
        Guid variantId = Guid.NewGuid();
        IntegrationEvent unknown = StockChanged(1, StockStatus.OutOfStock) with
        {
            Payload = new InventoryLevelChangedAvro { VariantId = variantId, Sku = "SKU-2", Status = (int)StockStatus.OutOfStock }
        };

        await RunUntilCommittedAsync(unknown);

        Assert.Equal(StockStatus.InStock, await GetStockStatusAsync());
        AssertWarning($"{unknown.EventId}", $"{variantId}");
        await AssertDeadLetterAsync(unknown, $"{variantId}");
    }

    [Fact]
    public async Task UnreadableMessageMovesToDeadLettersWithItsOriginalContent()
    {
        byte[] content = [0, 1, 2, 255];
        IntegrationEvent unreadable = new(Guid.NewGuid(), "key", "Unknown", null, Position(1), new UnreadableMessage(content, "Not Avro"));

        // The database fails first, and the message must survive that too
        _databaseFailures = 1;
        await RunUntilCommittedAsync(unreadable, StockChanged(2, StockStatus.LowStock));

        await AssertDeadLetterAsync(unreadable, Convert.ToBase64String(content));
        Assert.Equal("Not Avro", (await _dbContext.DeadLetterMessages.SingleAsync(CancellationToken.None)).ErrorReason);
        Assert.Equal(StockStatus.LowStock, await GetStockStatusAsync());
        VerifyCommitted(1, 2);
    }

    // Kafka already moved on, so committing a later event would lose the one that failed
    [Fact]
    public async Task DatabaseFailureDoesNotLoseTheEvent()
    {
        _databaseFailures = 1;
        IntegrationEvent failsFirst = StockChanged(1, StockStatus.OutOfStock);
        IntegrationEvent later = StockChanged(2, StockStatus.LowStock);

        await RunUntilCommittedAsync(failsFirst, later);

        Assert.Equal(2, await _dbContext.ProcessedEvents.CountAsync(CancellationToken.None));
        Assert.Equal(0, await _dbContext.DeadLetterMessages.CountAsync(CancellationToken.None));
        Assert.Equal(StockStatus.LowStock, await GetStockStatusAsync());
        Assert.Contains(_logger.Entries, x => x is { Level: LogLevel.Error, Exception: TimeoutException });
        VerifyCommitted(1, 2);
    }

    [Fact]
    public async Task StoppingWithoutEventsLogsNoError()
    {
        await _service.StartAsync(CancellationToken.None);
        await Task.Delay(100, CancellationToken.None);
        await _service.StopAsync(CancellationToken.None);

        Assert.DoesNotContain(_logger.Entries, x => x.Level >= LogLevel.Warning);
    }

    private MainDbContext CreateContext()
    {
        if (_databaseFailures > 0)
        {
            _databaseFailures--;
            throw new TimeoutException("Database down");
        }

        return postgres.CreateContext();
    }

    // Runs the service until the last event is committed
    private async Task RunUntilCommittedAsync(params IntegrationEvent[] events)
    {
        TaskCompletionSource committed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TopicPartitionOffset last = events[^1].Position;
        _consumerMock.Setup(x => x.Commit(last)).Callback(committed.SetResult);
        Array.ForEach(events, _events.Enqueue);

        await _service.StartAsync(CancellationToken.None);
        await committed.Task.WaitAsync(TimeSpan.FromSeconds(15), CancellationToken.None);
        await _service.StopAsync(CancellationToken.None);
    }

    private IntegrationEvent StockChanged(int position, StockStatus status) => new(
        Guid.NewGuid(),
        "key",
        nameof(InventoryLevelChangedAvro),
        new InventoryLevelChangedAvro { VariantId = _variant.Id, Sku = _variant.Sku, Status = (int)status },
        Position(position));

    private static TopicPartitionOffset Position(int position) => new("inventory", new Partition(0), new Offset(position));

    private Task<StockStatus> GetStockStatusAsync() =>
        _dbContext.ProductVariants.Where(x => x.Id == _variant.Id).Select(x => x.StockStatus).SingleAsync(CancellationToken.None);

    // The payload must hold the original values, or nobody can repair the event later
    private async Task AssertDeadLetterAsync(IntegrationEvent source, string payloadPart)
    {
        DeadLetterMessage deadLetter = await _dbContext.DeadLetterMessages.SingleAsync(CancellationToken.None);

        Assert.Equal(source.EventId, deadLetter.OriginalMessageId);
        Assert.Contains(payloadPart, deadLetter.Payload, StringComparison.Ordinal);
    }

    private void AssertWarning(params string[] details)
    {
        LogEntry warning = Assert.Single(_logger.Entries, x => x.Level >= LogLevel.Warning);

        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.All(details, x => Assert.Contains(x, warning.Message, StringComparison.Ordinal));
    }

    private void VerifyCommitted(params int[] positions)
    {
        Assert.Equal(positions.Select(Position), _consumerMock.Invocations
            .Where(x => x.Method.Name == nameof(IMessageConsumer.Commit))
            .Select(x => (TopicPartitionOffset)x.Arguments[0]!));
    }
}
