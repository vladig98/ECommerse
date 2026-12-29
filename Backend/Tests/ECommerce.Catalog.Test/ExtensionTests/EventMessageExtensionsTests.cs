using Avro.IO;
using System.Globalization;
using System.IO;

namespace ECommerce.Catalog.Test.ExtensionTests;

// Every event is also written and read with the real Avro schema,
// because Avro only notices a wrong value, such as a price with the wrong scale, while writing
public sealed class EventMessageExtensionsTests
{
    private static readonly CategoryEventDto Category = new(Guid.NewGuid(), "Laptops", "laptops");
    private static readonly ProductMediaEventDto Photo = new(Guid.NewGuid(), "https://cdn.example.com/a.jpg", "Front", MediaType.Image, 1, true);
    private static readonly ProductMediaEventDto Video = new(Guid.NewGuid(), "https://cdn.example.com/b.mp4", null, MediaType.Video, 2, false);
    private static readonly VariantAttributeEventDto Red = new(Guid.NewGuid(), "Color", "Red");
    private static readonly VariantAttributeEventDto Large = new(Guid.NewGuid(), "Size", "L");

    private static readonly List<ProductVariantEventDto> Variants =
    [
        new(Guid.NewGuid(), "SKU-1", 3.99m, "12345678", [Video], [Red, Large]),
        new(Guid.NewGuid(), "SKU-2", 10m, null, [], [])
    ];

    // --- Happy flows ---

    [Fact]
    public void ProductCreatedKeepsAllValues()
    {
        ProductCreated created = new(Guid.NewGuid(), "Laptop", "laptop", "Fast", "Brand", true, Category, [Photo, Video], Variants);

        ProductCreatedAvro avro = Send<ProductCreatedAvro>(CreateMessage(created));

        Assert.Equal(
            (created.Id, "Laptop", "laptop", "Fast", "Brand", true),
            (avro.Id, avro.Title, avro.Slug, avro.Description, avro.Brand, avro.IsActive));
        AssertRelatedEntities(avro.Category, avro.Media, avro.Variants);
    }

    [Fact]
    public void ProductUpdatedKeepsAllValues()
    {
        ProductUpdated updated = new(Guid.NewGuid(), "Laptop", "laptop", "Fast", "Brand", false, Category, [Photo, Video], Variants);

        ProductUpdatedAvro avro = Send<ProductUpdatedAvro>(CreateMessage(updated));

        Assert.Equal(
            (updated.Id, "Laptop", "laptop", "Fast", "Brand", false),
            (avro.Id, avro.Title, avro.Slug, avro.Description, avro.Brand, avro.IsActive));
        AssertRelatedEntities(avro.Category, avro.Media, avro.Variants);
    }

    [Fact]
    public void ProductDeletedKeepsId()
    {
        ProductDeleted deleted = new(Guid.NewGuid());

        Assert.Equal(deleted.Id, Send<ProductDeletedAvro>(CreateMessage(deleted)).Id);
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("3.99")]
    [InlineData("10")]
    [InlineData("10.5")]
    [InlineData("1000000")]
    public void ProductPriceChangedKeepsAllValues(string price)
    {
        decimal newPrice = decimal.Parse(price, CultureInfo.InvariantCulture);
        ProductPriceChanged changed = new(Guid.NewGuid(), Guid.NewGuid(), "SKU-1", newPrice);

        ProductPriceChangedAvro avro = Send<ProductPriceChangedAvro>(CreateMessage(changed));

        Assert.Equal((changed.ProductId, changed.VariantId, "SKU-1"), (avro.ProductId, avro.VariantId, avro.Sku));
        Assert.Equal(newPrice, (decimal)avro.NewPrice);
    }

    [Fact]
    public void OptionalValuesCanBeEmpty()
    {
        ProductCreated created = new(Guid.NewGuid(), "Laptop", "laptop", null, null, true, null, [], []);

        ProductCreatedAvro avro = Send<ProductCreatedAvro>(CreateMessage(created));

        Assert.Equal((null, null, null), (avro.Description, avro.Brand, avro.Category));
        Assert.Empty(avro.Media);
        Assert.Empty(avro.Variants);
    }

    // --- Messages that can never be sent ---

    [Fact]
    public void UnknownEventTypeIsRejected()
    {
        InvalidOperationException exception =
            Assert.Throws<InvalidOperationException>(() => CreateMessage("ProductPainted", "{}").ToAvro());

        Assert.Contains("ProductPainted", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(nameof(ProductCreated))]
    [InlineData(nameof(ProductUpdated))]
    [InlineData(nameof(ProductDeleted))]
    [InlineData(nameof(ProductPriceChanged))]
    public void EmptyOrBrokenEventIsRejected(string eventType)
    {
        InvalidOperationException exception =
            Assert.Throws<InvalidOperationException>(() => CreateMessage(eventType, "null").ToAvro());

        Assert.Contains(eventType, exception.Message, StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => CreateMessage(eventType, "{ not json").ToAvro());
    }

    [Fact]
    public void DeadLetterKeepsOriginalMessage()
    {
        EventMessage message = CreateMessage(new ProductDeleted(Guid.NewGuid()));
        Guid id = Guid.NewGuid();
        DateTime failedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        DeadLetterMessage deadLetter = message.ToDeadLetter(id, "Kafka said no", failedAt);

        Assert.Equal((id, message.Id, "OutboxPublisher"), (deadLetter.Id, deadLetter.OriginalMessageId, deadLetter.Source));
        Assert.Equal((message.Key, message.EventType, message.Value), (deadLetter.Key, deadLetter.EventType, deadLetter.Payload));
        Assert.Equal(("Kafka said no", failedAt), (deadLetter.ErrorReason, deadLetter.FailedAt));
    }

    // --- Helpers ---

    private static EventMessage CreateMessage<T>(T productEvent) => CreateMessage(typeof(T).Name, JsonSerializer.Serialize(productEvent));

    private static EventMessage CreateMessage(string eventType, string value) =>
        new() { Key = "key", EventType = eventType, Value = value };

    // Does what the producer and a consumer do with the message, without Kafka in between
    private static T Send<T>(EventMessage message) where T : ISpecificRecord
    {
        T sent = Assert.IsType<T>(message.ToAvro());

        using MemoryStream stream = new();
        new SpecificDatumWriter<T>(sent.Schema).Write(sent, new BinaryEncoder(stream));
        stream.Position = 0;

        return new SpecificDatumReader<T>(sent.Schema, sent.Schema).Read(default!, new BinaryDecoder(stream));
    }

    private static void AssertRelatedEntities(
        CategoryEventDtoAvro category, IList<ProductMediaEventDtoAvro> media, IList<ProductVariantEventDtoAvro> variants)
    {
        Assert.Equal((Category.Id, Category.Name, Category.Slug), (category.Id, category.Name, category.Slug));
        AssertMedia([Photo, Video], media);

        Assert.Equal(
            Variants.Select(x => (x.Id, x.Sku, x.BasePrice, x.Gtin)),
            variants.Select(x => (x.Id, x.Sku, (decimal)x.BasePrice, (string?)x.Gtin)));
        AssertMedia([Video], variants[0].Media);
        Assert.Equal(
            [(Red.Id, "Color", "Red"), (Large.Id, "Size", "L")],
            variants[0].Attributes.Select(x => (x.Id, x.Name, x.Value)));
        Assert.Empty(variants[1].Media);
        Assert.Empty(variants[1].Attributes);
    }

    private static void AssertMedia(List<ProductMediaEventDto> expected, IList<ProductMediaEventDtoAvro> actual) =>
        Assert.Equal(expected, actual.Select(x =>
            new ProductMediaEventDto(x.Id, x.Url, x.AltText, (MediaType)x.Type, x.DisplayOrder, x.IsPrimary)));
}