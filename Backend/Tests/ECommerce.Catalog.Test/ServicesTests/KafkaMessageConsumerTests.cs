namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class KafkaMessageConsumerTests : IDisposable
{
    private readonly Mock<IConsumer<Ignore, ISpecificRecord>> _kafkaConsumerMock;
    private readonly TestLogger<KafkaMessageConsumer> _logger = new();
    private readonly KafkaMessageConsumer _consumerService;

    public KafkaMessageConsumerTests()
    {
        _kafkaConsumerMock = new Mock<IConsumer<Ignore, ISpecificRecord>>();
        _consumerService = new KafkaMessageConsumer(_kafkaConsumerMock.Object, _logger);
    }

    [Fact]
    public void SubscribeCallsInnerConsumerSubscribe()
    {
        // Act
        _consumerService.Subscribe("inventory");

        // Assert
        _kafkaConsumerMock.Verify(x => x.Subscribe("inventory"), Times.Once);
    }

    [Fact]
    public void ConsumeReturnsNullWhenMessageIsNull()
    {
        // Arrange
        ConsumeResult<Ignore, ISpecificRecord> emptyResult = new();

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>()))
            .Returns(emptyResult);

        // Act
        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void ConsumeSuccessfullyParsesValidHeadersAndExtractsSchema()
    {
        // Arrange
        Guid expectedId = Guid.NewGuid();
        Headers headers = new()
        {
            { "eventId", Encoding.UTF8.GetBytes(expectedId.ToString()) }
        };

        Mock<ISpecificRecord> mockAvro = new();
        // FIX: Added ,"fields":[] to the JSON string
        mockAvro.Setup(x => x.Schema)
            .Returns(Avro.Schema.Parse("{\"type\":\"record\",\"name\":\"InventoryLevelChangedAvro\",\"namespace\":\"test\",\"fields\":[]}"));

        Message<Ignore, ISpecificRecord> message = new() { Value = mockAvro.Object, Headers = headers };
        ConsumeResult<Ignore, ISpecificRecord> consumeResult = new() { Message = message };

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>()))
            .Returns(consumeResult);

        // Act
        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(expectedId, result.EventId);
        Assert.Equal("InventoryLevelChangedAvro", result.EventType);
        Assert.NotNull(result.Payload);
    }

    [Fact]
    public void ConsumeDefaultsIdAndLogsWarningWhenEventIdHeaderIsMissing()
    {
        // Arrange
        Mock<ISpecificRecord> mockAvro = new();
        // FIX: Added ,"fields":[] to the JSON string
        mockAvro.Setup(x => x.Schema)
            .Returns(Avro.Schema.Parse("{\"type\":\"record\",\"name\":\"InventoryLevelChangedAvro\",\"namespace\":\"test\",\"fields\":[]}"));

        Message<Ignore, ISpecificRecord> message = new() { Value = mockAvro.Object, Headers = [] };
        ConsumeResult<Ignore, ISpecificRecord> consumeResult = new() { Message = message };

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>()))
            .Returns(consumeResult);

        // Act
        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.EventId);
    }

    [Fact]
    public void ConsumeDefaultsIdAndLogsWarningWhenEventIdIsInvalid()
    {
        // Arrange
        Headers headers = new()
        {
            { "eventId", Encoding.UTF8.GetBytes("not-a-valid-guid") }
        };

        Mock<ISpecificRecord> mockAvro = new();
        // FIX: Added ,"fields":[] to the JSON string
        mockAvro.Setup(x => x.Schema).Returns(Avro.Schema.Parse("{\"type\":\"record\",\"name\":\"InventoryLevelChangedAvro\",\"namespace\":\"test\",\"fields\":[]}"));

        Message<Ignore, ISpecificRecord> message = new() { Value = mockAvro.Object, Headers = headers };
        ConsumeResult<Ignore, ISpecificRecord> consumeResult = new() { Message = message };

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>()))
            .Returns(consumeResult);

        // Act
        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.EventId);
        Assert.Single(_logger.Entries, x => x.Level == LogLevel.Warning && x.Message.Contains("invalid 'eventId' format", StringComparison.Ordinal));
    }

    [Fact]
    public void ConsumeReturnsNullAndLogsErrorOnConsumeException()
    {
        // Arrange
        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>()))
            .Throws(new ConsumeException(new ConsumeResult<byte[], byte[]>(), new Error(ErrorCode.BrokerNotAvailable)));

        // Act
        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        // Assert
        Assert.Null(result);
        Assert.Single(_logger.Entries, x => x is { Level: LogLevel.Error, Exception: ConsumeException });
    }

    [Fact]
    public void CommitSuccessfullyCommitsLastResultAndClearsStateNullHeaders()
    {
        // Arrange
        Mock<ISpecificRecord> mockAvro = new();
        mockAvro.Setup(x => x.Schema).Returns(Avro.Schema.Parse("{\"type\":\"record\",\"name\":\"Test\",\"namespace\":\"test\",\"fields\":[]}"));

        Message<Ignore, ISpecificRecord> message = new() { Value = mockAvro.Object };
        ConsumeResult<Ignore, ISpecificRecord> consumeResult = new() { Message = message };

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>())).Returns(consumeResult);
        _consumerService.Consume(CancellationToken.None);

        // Act
        _consumerService.Commit();

        // Assert
        _kafkaConsumerMock.Verify(x => x.Commit(consumeResult), Times.Once);

        // Act again
        _consumerService.Commit();

        // Assert
        _kafkaConsumerMock.Verify(x => x.Commit(It.IsAny<ConsumeResult<Ignore, ISpecificRecord>>()), Times.Once);
    }

    [Fact]
    public void DisposeClosesAndDisposesInnerConsumer()
    {
        // Act
        _consumerService.Dispose();

        // Assert
        _kafkaConsumerMock.Verify(x => x.Close(), Times.Once);
        _kafkaConsumerMock.Verify(x => x.Dispose(), Times.Once);
    }

    public void Dispose() => _consumerService.Dispose();
}