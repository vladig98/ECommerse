namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class KafkaMessageProducerTests : IDisposable
{
    private readonly Mock<IProducer<string, ISpecificRecord>> _producerMock;
    private readonly KafkaMessageProducer _producerService;

    public KafkaMessageProducerTests()
    {
        _producerMock = new Mock<IProducer<string, ISpecificRecord>>();
        _producerService = new KafkaMessageProducer(_producerMock.Object, TimeProvider.System);
    }

    [Fact]
    public async Task PublishAsyncSuccessfullyBuildsAndSendsKafkaMessage()
    {
        // Arrange
        string topic = "products";
        string key = "product-123";
        Mock<ISpecificRecord> mockAvroEvent = new();

        _producerMock.Setup(x => x.ProduceAsync(topic, It.IsAny<Message<string, ISpecificRecord>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeliveryResult<string, ISpecificRecord>());

        // Act
        await _producerService.PublishAsync(topic, key, mockAvroEvent.Object, Guid.NewGuid(), CancellationToken.None);

        // Assert
        // Verify that the inner Kafka producer is called with the key and exact ISpecificRecord
        _producerMock.Verify(x => x.ProduceAsync(
            topic,
            It.Is<Message<string, ISpecificRecord>>(m =>
                m.Key == key &&
                m.Value == mockAvroEvent.Object
            ),
            CancellationToken.None),
            Times.Once);
    }

    // Consumers recognise duplicates by this ID, so they must be able to read what the producer writes
    [Fact]
    public async Task ConsumerReadsEventIdOfProducer()
    {
        Guid eventId = Guid.NewGuid();
        Message<string, ISpecificRecord> sent = null!;
        _producerMock.Setup(x => x.ProduceAsync(It.IsAny<string>(), It.IsAny<Message<string, ISpecificRecord>>(), It.IsAny<CancellationToken>()))
            .Callback((string _, Message<string, ISpecificRecord> message, CancellationToken _) => sent = message)
            .ReturnsAsync(new DeliveryResult<string, ISpecificRecord>());

        await _producerService.PublishAsync("products", "key", new ProductDeletedAvro(), eventId, CancellationToken.None);

        Mock<IConsumer<Ignore, ISpecificRecord>> kafkaConsumer = new();
        kafkaConsumer.Setup(x => x.Consume(It.IsAny<CancellationToken>())).Returns(new ConsumeResult<Ignore, ISpecificRecord>
        {
            Message = new Message<Ignore, ISpecificRecord> { Value = sent.Value, Headers = sent.Headers }
        });
        using KafkaMessageConsumer consumer = new(kafkaConsumer.Object, NullLogger<KafkaMessageConsumer>.Instance);

        Assert.Equal(eventId, consumer.Consume(CancellationToken.None)?.EventId);
    }

    [Fact]
    public void DisposeSuccessfullyDisposesInnerProducer()
    {
        // Act
        _producerService.Dispose();

        // Assert
        _producerMock.Verify(x => x.Dispose(), Times.Once);
    }

    public void Dispose() => _producerService.Dispose();
}