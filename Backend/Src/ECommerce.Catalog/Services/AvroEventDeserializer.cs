namespace ECommerce.Catalog.Services;

// Creates the class that matches the schema of each message. Confluent's AvroDeserializer can't do that,
// because it always creates the type it was given, and ISpecificRecord is an interface.
public class AvroEventDeserializer(ISchemaRegistryClient schemaRegistry) : IAsyncDeserializer<ISpecificRecord>
{
    // Every message starts with a zero and the 4 byte ID of its schema
    private const byte MagicByte = 0;
    private const int HeaderSize = 5;

    /// <exception cref="InvalidDataException">The message itself is broken, so reading it again can't work.</exception>
    /// <exception cref="HttpRequestException">The schema registry can't be reached, so reading it again later can work.</exception>
    public async Task<ISpecificRecord> DeserializeAsync(ReadOnlyMemory<byte> data, bool isNull, SerializationContext context)
    {
        if (isNull)
        {
            return null!;
        }

        if (data.Length < HeaderSize || data.Span[0] != MagicByte)
        {
            throw new InvalidDataException("The message is not in the Avro format.");
        }

        int schemaId = BinaryPrimitives.ReadInt32BigEndian(data.Span[1..HeaderSize]);
        string writerSchema = await GetSchemaAsync(schemaId);

        try
        {
            return Read(writerSchema, data[HeaderSize..]);
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException($"The message doesn't match its schema {schemaId}: {ex.Message}", ex);
        }
    }

    private async Task<string> GetSchemaAsync(int schemaId)
    {
        try
        {
            // The client caches schemas, so this is a request only for the first message with this ID
            return (await schemaRegistry.GetSchemaAsync(schemaId)).SchemaString;
        }
        catch (SchemaRegistryException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            throw new InvalidDataException($"The schema {schemaId} does not exist.", ex);
        }
    }

    private static ISpecificRecord Read(string schema, ReadOnlyMemory<byte> data)
    {
        Avro.Schema writerSchema = Avro.Schema.Parse(schema);

        Type eventType = typeof(AvroEventDeserializer).Assembly.GetType(writerSchema.Fullname)
            ?? throw new InvalidDataException($"The event type {writerSchema.Fullname} is unknown.");

        ISpecificRecord record = (ISpecificRecord)Activator.CreateInstance(eventType)!;
        using MemoryStream stream = new(data.ToArray());

        // Knowing both schemas, Avro can also read messages from an older or newer version of the event
        return new SpecificDatumReader<ISpecificRecord>(writerSchema, record.Schema).Read(record, new BinaryDecoder(stream));
    }
}
