namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class AvroEventDeserializerTests
{
    private const int SchemaId = 7;

    private readonly InventoryLevelChangedAvro _event = new() { VariantId = Guid.NewGuid(), Sku = "SKU-1", Status = 3 };
    private readonly Mock<ISchemaRegistryClient> _registryMock = new();
    private readonly AvroEventDeserializer _deserializer;

    public AvroEventDeserializerTests()
    {
        _deserializer = new AvroEventDeserializer(_registryMock.Object);
        SetupSchema(_event.Schema.ToString());
    }

    [Fact]
    public async Task ReadsEventIntoItsOwnType()
    {
        InventoryLevelChangedAvro result = Assert.IsType<InventoryLevelChangedAvro>(await DeserializeAsync(Serialize(_event)));

        Assert.Equal((_event.VariantId, _event.Sku, _event.Status), (result.VariantId, result.Sku, result.Status));
    }

    // The other service may already send a newer version of the event
    [Fact]
    public async Task IgnoresFieldsThatThisServiceDoesNotKnow()
    {
        JsonNode schema = JsonNode.Parse(_event.Schema.ToString())!;
        schema["fields"]!.AsArray().Add(JsonNode.Parse("""{ "name": "Warehouse", "type": "string" }"""));
        SetupSchema(schema.ToJsonString());

        byte[] newer = [.. Serialize(_event), 2, (byte)'A']; // The text "A", with its length in front

        Assert.Equal(_event.Sku, Assert.IsType<InventoryLevelChangedAvro>(await DeserializeAsync(newer)).Sku);
    }

    [Fact]
    public async Task ReturnsNullForEmptyMessage()
    {
        Assert.Null(await _deserializer.DeserializeAsync(default, isNull: true, default));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("\0\0\0")]
    public async Task RejectsMessagesThatAreNotAvro(string message)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => DeserializeAsync(Encoding.UTF8.GetBytes(message)));

        _registryMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RejectsMessagesThatEndTooEarly()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => DeserializeAsync(Serialize(_event)[..^5]));
    }

    [Fact]
    public async Task RejectsUnknownEventTypes()
    {
        SetupSchema("""{ "type": "record", "name": "OrderPlacedAvro", "namespace": "ECommerce.Orders", "fields": [] }""");

        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => DeserializeAsync(Serialize(_event)));

        Assert.Contains("ECommerce.Orders.OrderPlacedAvro", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RejectsMessagesWithSchemaThatDoesNotExist()
    {
        SetupRegistryFailure(new SchemaRegistryException("Schema not found", HttpStatusCode.NotFound, 40403));

        await Assert.ThrowsAsync<InvalidDataException>(() => DeserializeAsync(Serialize(_event)));
    }

    // The message is fine, so it must not be reported as broken
    [Fact]
    public async Task RegistryFailuresAreNotReportedAsBrokenMessages()
    {
        foreach (Exception failure in new Exception[]
        {
            new HttpRequestException("Connection refused"),
            new TaskCanceledException("Timeout"),
            new SchemaRegistryException("Internal error", HttpStatusCode.InternalServerError, 50001),
            new SchemaRegistryException("Wrong password", HttpStatusCode.Unauthorized, 401)
        })
        {
            SetupRegistryFailure(failure);

            Assert.Same(failure, await Record.ExceptionAsync(() => DeserializeAsync(Serialize(_event))));
        }
    }

    private Task<ISpecificRecord> DeserializeAsync(byte[] message) => _deserializer.DeserializeAsync(message, isNull: false, default);

    private void SetupSchema(string schema)
    {
        _registryMock.Setup(x => x.GetSchemaAsync(SchemaId, It.IsAny<string>()))
            .ReturnsAsync(new Confluent.SchemaRegistry.Schema(schema, SchemaType.Avro));
    }

    private void SetupRegistryFailure(Exception failure)
    {
        _registryMock.Setup(x => x.GetSchemaAsync(SchemaId, It.IsAny<string>())).ThrowsAsync(failure);
    }

    // The format that Confluent's serializer writes: a zero, the schema ID and the event
    private static byte[] Serialize(ISpecificRecord record)
    {
        using MemoryStream stream = new();
        stream.Write([0, 0, 0, 0, SchemaId]);
        new SpecificDatumWriter<ISpecificRecord>(record.Schema).Write(record, new Avro.IO.BinaryEncoder(stream));

        return stream.ToArray();
    }
}
