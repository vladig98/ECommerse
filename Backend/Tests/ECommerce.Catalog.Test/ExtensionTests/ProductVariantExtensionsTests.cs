namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class ProductVariantExtensionsTests
{
    private readonly VariantAttributeModel _red = new() { Name = "Color", Value = "Red" };
    private readonly ProductMedia _photo = new() { Url = "variant.png" };
    private readonly ProductVariant _variant;

    public ProductVariantExtensionsTests()
    {
        _variant = new ProductVariant
        {
            ProductId = Guid.NewGuid(),
            Sku = "SKU-1",
            BasePrice = 99.99m,
            Gtin = "123",
            StockStatus = StockStatus.LowStock,
            Media = [_photo],
            VariantAttributes = [new ProductVariantAttributeModel { AttributeId = _red.Id, Attribute = _red }],
            CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc),
            Version = Guid.NewGuid()
        };
    }

    [Fact]
    public void ToModelMapsEveryFieldWhenCreating()
    {
        CreateProductMediaDto photo = new("new.png", null, MediaType.Image, 1, true);

        AssertMapped(new CreateProductVariantDto("SKU-2", 150m, "456", [photo], [_red.Id]).ToModel());
    }

    [Fact]
    public void ToModelMapsEveryFieldWhenAddedByAnUpdate()
    {
        ProductVariant variant = new UpdateProductVariantDto(Guid.Empty, "SKU-2", 150m, "456", [NewPhoto()], [_red.Id]).ToModel();

        AssertMapped(variant);
        Assert.NotEqual(Guid.Empty, variant.Id);
    }

    [Fact]
    public void UpdateReplacesOnlyEditableFields()
    {
        (Guid id, DateTime createdAt, Guid version) = (_variant.Id, _variant.CreatedAt, _variant.Version);

        _variant.Update(CreateUpdate([ToUpdate(_photo)], [_red.Id]));

        Assert.Equal("SKU-2", _variant.Sku);
        Assert.Equal(150m, _variant.BasePrice);
        Assert.Equal("456", _variant.Gtin);

        // Stock comes from the inventory service, so an edit must not reset it
        Assert.Equal(StockStatus.LowStock, _variant.StockStatus);
        Assert.Equal((id, createdAt, version), (_variant.Id, _variant.CreatedAt, _variant.Version));
    }

    [Fact]
    public void UpdateKeepsAddsAndRemovesMedia()
    {
        ProductMedia removed = new() { Url = "removed.png" };
        _variant.Media.Add(removed);

        _variant.Update(CreateUpdate([ToUpdate(_photo) with { Url = "changed.png" }, NewPhoto()], [_red.Id]));

        Assert.Equal(["changed.png", "new.png"], _variant.Media.Select(x => x.Url));
        Assert.Same(_photo, _variant.Media.First());
    }

    [Fact]
    public void UpdateKeepsAddsAndRemovesAttributes()
    {
        Guid removedId = Guid.NewGuid();
        Guid addedId = Guid.NewGuid();
        ProductVariantAttributeModel kept = _variant.VariantAttributes.Single();
        _variant.VariantAttributes.Add(new ProductVariantAttributeModel { AttributeId = removedId });

        _variant.Update(CreateUpdate([], [_red.Id, addedId]));

        Assert.Equal([_red.Id, addedId], _variant.VariantAttributes.Select(x => x.AttributeId));
        Assert.Same(kept, _variant.VariantAttributes.First());
    }

    [Fact]
    public void ToDtoMapsEveryField()
    {
        ProductVariantDto expected = new(
            _variant.Id, _variant.CreatedAt, _variant.UpdatedAt, _variant.Version, "SKU-1", 99.99m, "123", [_photo.ToDto()], [_red.ToDto()]);

        Assert.Equivalent(expected, _variant.ToDto(), strict: true);
    }

    [Fact]
    public void ToEventDataMapsEveryField()
    {
        ProductVariantEventDto expected = new(_variant.Id, "SKU-1", 99.99m, "123", [_photo.ToEventData()], [_red.ToEventData()]);

        Assert.Equivalent(expected, _variant.ToEventData(), strict: true);
    }

    [Fact]
    public void ToPriceChangeEventDataMapsEveryField()
    {
        Assert.Equal(
            new ProductPriceChanged(_variant.ProductId, _variant.Id, "SKU-1", 99.99m),
            _variant.ToPriceChangeEventData());
    }

    [Theory]
    [InlineData(StockStatus.InStock, "https://schema.org/InStock")]
    [InlineData(StockStatus.LowStock, "https://schema.org/LimitedAvailability")]
    [InlineData(StockStatus.OutOfStock, "https://schema.org/OutOfStock")]
    [InlineData((StockStatus)99, "https://schema.org/OutOfStock")]
    public void ToSchemaDtoMapsStockStatus(StockStatus status, string availability)
    {
        _variant.StockStatus = status;

        Assert.Equal(new OfferJsonLdDto(Sku: "SKU-1", Price: 99.99m, Availability: availability), _variant.ToSchemaDto());
    }

    [Fact]
    public void MissingCollectionsBecomeEmpty()
    {
        _variant.Media = null!;
        _variant.VariantAttributes = null!;

        Assert.Empty(_variant.ToDto().Media);
        Assert.Empty(_variant.ToDto().Attributes);
        Assert.Empty(_variant.ToEventData().Media);
        Assert.Empty(_variant.ToEventData().Attributes);
    }

    [Fact]
    public void AttributesThatAreNotLoadedAreLeftOut()
    {
        _variant.VariantAttributes = [new ProductVariantAttributeModel { AttributeId = Guid.NewGuid() }];

        Assert.Empty(_variant.ToDto().Attributes);
        Assert.Empty(_variant.ToEventData().Attributes);
    }

    private void AssertMapped(ProductVariant variant)
    {
        Assert.Equal("SKU-2", variant.Sku);
        Assert.Equal(150m, variant.BasePrice);
        Assert.Equal("456", variant.Gtin);
        Assert.Equal("new.png", Assert.Single(variant.Media).Url);
        Assert.Equal(_red.Id, Assert.Single(variant.VariantAttributes).AttributeId);
    }

    private UpdateProductVariantDto CreateUpdate(List<UpdateProductMediaDto> media, List<Guid> attributes) =>
        new(_variant.Id, "SKU-2", 150m, "456", media, attributes);

    private static UpdateProductMediaDto ToUpdate(ProductMedia media) =>
        new(media.Id, media.Url, media.AltText, media.Type, media.DisplayOrder, media.IsPrimary);

    private static UpdateProductMediaDto NewPhoto() => new(Guid.Empty, "new.png", null, MediaType.Image, 1, true);
}