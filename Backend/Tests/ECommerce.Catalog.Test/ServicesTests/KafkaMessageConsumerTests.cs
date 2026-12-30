namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class KafkaMessageConsumerTests : IDisposable
{
    private readonly Mock<IConsumer<string, ISpecificRecord>> _kafkaConsumerMock;
    private readonly TestLogger<KafkaMessageConsumer> _logger = new();
    private readonly KafkaMessageConsumer _consumerService;
    private readonly TopicPartitionOffset _position = new("inventory", new Partition(2), new Offset(41));
    private readonly TopicPartitionOffset _nextPosition = new("inventory", new Partition(2), new Offset(42));

    public KafkaMessageConsumerTests()
    {
        _kafkaConsumerMock = new Mock<IConsumer<string, ISpecificRecord>>();
        _consumerService = new KafkaMessageConsumer(_kafkaConsumerMock.Object, new GuidGenerator(), _logger);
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
    public void EmptyMessageIsUnreadable()
    {
        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>())).Returns(new ConsumeResult<string, ISpecificRecord>
        {
            TopicPartitionOffset = _position,
            Message = new Message<string, ISpecificRecord> { Key = "variant-1", Value = null! }
        });

        IntegrationEvent result = _consumerService.Consume(CancellationToken.None);

        Assert.Null(result.Payload);
        Assert.Equal(new UnreadableMessage(null, "The message is empty."), result.Unreadable);
        Assert.Equal(("variant-1", _nextPosition), (result.Key, result.Position));
    }

    // The original bytes are needed to repair the message, and the position to get past it
    [Fact]
    public void BrokenMessageIsReturnedWithItsOriginalContent()
    {
        Guid eventId = Guid.NewGuid();
        byte[] value = Encoding.UTF8.GetBytes("garbage");
        SetupFailure(ErrorCode.Local_ValueDeserialization, new InvalidDataException("Not Avro"), value, eventId);

        IntegrationEvent result = _consumerService.Consume(CancellationToken.None);

        Assert.Null(result.Payload);
        Assert.Equal(new UnreadableMessage(value, "Not Avro"), result.Unreadable);
        Assert.Equal((eventId, "key", _nextPosition), (result.EventId, result.Key, result.Position)); // Without the 0 in the key
        _kafkaConsumerMock.Verify(x => x.Seek(It.IsAny<TopicPartitionOffset>()), Times.Never);
    }

    // Kafka moves on after a failure, so without going back a good message would be lost
    [Fact]
    public void RegistryFailureGoesBackToTheSameMessage()
    {
        SetupFailure(ErrorCode.Local_ValueDeserialization, new HttpRequestException("Connection refused"), [], Guid.NewGuid());

        Assert.Throws<ConsumeException>(() => _consumerService.Consume(CancellationToken.None));

        _kafkaConsumerMock.Verify(x => x.Seek(_position), Times.Once);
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
        mockAvro.Setup(x => x.Schema)
            .Returns(Avro.Schema.Parse("{\"type\":\"record\",\"name\":\"InventoryLevelChangedAvro\",\"namespace\":\"test\",\"fields\":[]}"));

        Message<string, ISpecificRecord> message = new() { Value = mockAvro.Object, Headers = headers };
        ConsumeResult<string, ISpecificRecord> consumeResult = new() { Message = message };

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
        mockAvro.Setup(x => x.Schema)
            .Returns(Avro.Schema.Parse("{\"type\":\"record\",\"name\":\"InventoryLevelChangedAvro\",\"namespace\":\"test\",\"fields\":[]}"));

        Message<string, ISpecificRecord> message = new() { Value = mockAvro.Object, Headers = [] };
        ConsumeResult<string, ISpecificRecord> consumeResult = new() { Message = message };

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>()))
            .Returns(consumeResult);

        // Act
        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.EventId);
        Assert.Single(_logger.Entries, x => x.Level == LogLevel.Warning);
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
        mockAvro.Setup(x => x.Schema).Returns(Avro.Schema.Parse("{\"type\":\"record\",\"name\":\"InventoryLevelChangedAvro\",\"namespace\":\"test\",\"fields\":[]}"));

        Message<string, ISpecificRecord> message = new() { Value = mockAvro.Object, Headers = headers };
        ConsumeResult<string, ISpecificRecord> consumeResult = new() { Message = message };

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>()))
            .Returns(consumeResult);

        // Act
        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.EventId);
        Assert.Single(_logger.Entries, x => x.Level == LogLevel.Warning && x.Message.Contains("missing or invalid 'eventId'", StringComparison.Ordinal));
    }

    // It isn't about one message, so there is nothing to go back to or to put in the dead letters
    [Fact]
    public void KafkaFailureIsPassedOn()
    {
        SetupFailure(ErrorCode.BrokerNotAvailable, null, [], Guid.NewGuid());

        Assert.Throws<ConsumeException>(() => _consumerService.Consume(CancellationToken.None));

        _kafkaConsumerMock.Verify(x => x.Seek(It.IsAny<TopicPartitionOffset>()), Times.Never);
    }

    // Kafka continues at the committed position, so it must be the one after the message
    [Fact]
    public void ConsumedEventHasKeyAndPositionOfNextMessage()
    {
        TopicPartition partition = new("inventory", new Partition(2));
        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>())).Returns(new ConsumeResult<string, ISpecificRecord>
        {
            TopicPartitionOffset = new TopicPartitionOffset(partition, new Offset(41)),
            Message = new Message<string, ISpecificRecord> { Key = "variant-1", Value = new InventoryLevelChangedAvro() }
        });

        IntegrationEvent? result = _consumerService.Consume(CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("variant-1", result.Key);
        Assert.Equal(new TopicPartitionOffset(partition, new Offset(42)), result.Position);
    }

    [Fact]
    public void CommitSendsExactlyTheGivenPosition()
    {
        TopicPartitionOffset position = new("inventory", new Partition(2), new Offset(42));

        _consumerService.Commit(position);

        _kafkaConsumerMock.Verify(x => x.Commit(It.Is<IEnumerable<TopicPartitionOffset>>(p => p.Single() == position)), Times.Once);
    }

    // Close leaves the consumer group. The container disposes the inner consumer, because it created it
    [Fact]
    public void DisposeLeavesTheConsumerGroup()
    {
        _consumerService.Dispose();

        _kafkaConsumerMock.Verify(x => x.Close(), Times.Once);
    }

    private void SetupFailure(ErrorCode code, Exception? cause, byte[] value, Guid eventId)
    {
        ConsumeResult<byte[], byte[]> record = new()
        {
            TopicPartitionOffset = _position,
            Message = new Message<byte[], byte[]>
            {
                Key = Encoding.UTF8.GetBytes("k\0ey"),
                Value = value,
                Headers = [new Header("eventId", Encoding.UTF8.GetBytes(eventId.ToString()))]
            }
        };

        _kafkaConsumerMock.Setup(x => x.Consume(It.IsAny<CancellationToken>())).Throws(new ConsumeException(record, new Error(code), cause));
    }

    public void Dispose() => _consumerService.Dispose();
}
