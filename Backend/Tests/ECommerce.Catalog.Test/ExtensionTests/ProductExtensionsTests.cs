namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class ProductExtensionsTests
{
    private readonly Category _category = new() { Name = "Laptops", Slug = "laptops" };
    private readonly ProductMedia _photo = new() { Url = "product.png" };
    private readonly ProductMedia _variantPhoto = new() { Url = "variant.png" };
    private readonly ProductVariant _variant;
    private readonly Product _product;

    public ProductExtensionsTests()
    {
        _variant = new ProductVariant { Sku = "SKU-1", BasePrice = 10m, Media = [_variantPhoto] };
        _variantPhoto.ProductVariantId = _variant.Id;

        _product = new Product
        {
            Title = "Laptop",
            Slug = "laptop",
            Description = "Text",
            Brand = "Brand",
            IsActive = true,
            CategoryId = _category.Id,
            Category = _category,

            // EF also puts the photos of variants here, because they belong to the product too
            Media = [_photo, _variantPhoto],
            Variants = [_variant],
            CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc),
            Version = Guid.NewGuid()
        };
    }

    // --- Creating and updating ---

    [Fact]
    public void ToModelMapsEveryField()
    {
        CreateProductMediaDto photo = new("new.png", null, MediaType.Image, 1, true);
        CreateProductDto dto = new("Phone", "phone", "New text", "New brand", false, Guid.NewGuid(),
            [photo], [new CreateProductVariantDto("SKU-2", 20m, null, [photo with { Url = "new-variant.png" }], [])]);

        Product product = dto.ToModel();

        AssertFields(product, dto.CategoryId);
        Assert.Equal("new.png", Assert.Single(product.Media).Url);

        ProductVariant variant = Assert.Single(product.Variants);
        Assert.Equal("SKU-2", variant.Sku);
        Assert.Equal(product.Id, Assert.Single(variant.Media).ProductId);
    }

    [Fact]
    public void UpdateReplacesOnlyEditableFields()
    {
        (Guid id, DateTime createdAt, Guid version) = (_product.Id, _product.CreatedAt, _product.Version);
        UpdateProductDto dto = new("Phone", "phone", "New text", "New brand", false, Guid.NewGuid(), [], []);

        _product.Update(dto);

        AssertFields(_product, dto.CategoryId);
        Assert.Equal((id, createdAt, version), (_product.Id, _product.CreatedAt, _product.Version));
    }

    [Fact]
    public void UpdateKeepsAddsAndRemovesMedia()
    {
        ProductMedia removed = new() { Url = "removed.png" };
        _product.Media.Add(removed);

        _product.Update(CreateUpdate([ToUpdate(_photo) with { Url = "changed.png" }, NewPhoto("new.png")], [ToUpdate(_variant)]));

        // The photo of the variant is not in the list of the product, but that must not remove it
        Assert.Equal(["changed.png", "variant.png", "new.png"], _product.Media.Select(x => x.Url));
        Assert.Same(_photo, _product.Media.First());
    }

    [Fact]
    public void UpdateKeepsAddsAndRemovesVariants()
    {
        ProductVariant removed = new() { Sku = "SKU-REMOVED" };
        _product.Variants.Add(removed);
        UpdateProductVariantDto added = new(Guid.Empty, "SKU-2", 20m, null, [NewPhoto("new-variant.png")], []);

        _product.Update(CreateUpdate([ToUpdate(_photo)], [ToUpdate(_variant) with { Sku = "SKU-1B" }, added]));

        Assert.Equal(["SKU-1B", "SKU-2"], _product.Variants.Select(x => x.Sku));
        Assert.Same(_variant, _product.Variants.First());
        Assert.All(_product.Variants.SelectMany(x => x.Media), x => Assert.Equal(_product.Id, x.ProductId));
    }

    [Fact]
    public void UpdateRemovesMediaOfVariantFromTheProductToo()
    {
        _product.Update(CreateUpdate([ToUpdate(_photo)], [ToUpdate(_variant) with { Media = [] }]));

        Assert.Empty(_variant.Media);
        Assert.Same(_photo, Assert.Single(_product.Media));
    }

    [Fact]
    public void UpdateRemovesMediaTogetherWithItsVariant()
    {
        _product.Update(CreateUpdate([ToUpdate(_photo)], []));

        Assert.Empty(_product.Variants);
        Assert.Same(_photo, Assert.Single(_product.Media));
    }

    // --- Reading ---

    [Fact]
    public void ToDtoMapsEveryFieldAndLeavesOutMediaOfVariants()
    {
        ProductDto expected = new(
            _product.Id, _product.CreatedAt, _product.UpdatedAt, _product.Version, "Laptop", "laptop", "Text", "Brand", true,
            _category.ToDto(), [_photo.ToDto()], [_variant.ToDto()], _product.ToSchemaDto());

        Assert.Equivalent(expected, _product.ToDto(), strict: true);
    }

    [Fact]
    public void ToSchemaDtoMapsEveryField()
    {
        ProductJsonLdDto expected = new(
            Name: "Laptop", Description: "Text", Brand: new BrandJsonLdDto(Name: "Brand"), Offers: [_variant.ToSchemaDto()]);

        Assert.Equivalent(expected, _product.ToSchemaDto(), strict: true);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ToSchemaDtoLeavesOutBlankBrand(string? brand)
    {
        _product.Brand = brand;

        Assert.Null(_product.ToSchemaDto().Brand);
    }

    [Fact]
    public void ToEventDataMapsEveryFieldAndLeavesOutMediaOfVariants()
    {
        ProductCreated expected = new(
            _product.Id, "Laptop", "laptop", "Text", "Brand", true,
            _category.ToEventData(), [_photo.ToEventData()], [_variant.ToEventData()]);

        Assert.Equivalent(expected, _product.ToEventData(), strict: true);
    }

    [Fact]
    public void ToEventDataUpdateMapsEveryFieldAndLeavesOutMediaOfVariants()
    {
        ProductUpdated expected = new(
            _product.Id, "Laptop", "laptop", "Text", "Brand", true,
            _category.ToEventData(), [_photo.ToEventData()], [_variant.ToEventData()]);

        Assert.Equivalent(expected, _product.ToEventDataUpdate(), strict: true);
    }

    [Fact]
    public void ToEventDataDeleteContainsOnlyTheId()
    {
        Assert.Equal(new ProductDeleted(_product.Id), _product.ToEventDataDelete());
    }

    [Fact]
    public void MissingRelatedDataIsHandled()
    {
        _product.Category = null!;
        _product.Media = null!;
        _product.Variants = null!;

        ProductDto dto = _product.ToDto();
        Assert.Null(dto.Category);
        Assert.Empty(dto.Media);
        Assert.Empty(dto.Variants);
        Assert.Empty(dto.LdSchema.Offers!);

        ProductCreated created = _product.ToEventData();
        Assert.Null(created.Category);
        Assert.Empty(created.Media);
        Assert.Empty(created.Variants);

        ProductUpdated updated = _product.ToEventDataUpdate();
        Assert.Null(updated.Category);
        Assert.Empty(updated.Media);
        Assert.Empty(updated.Variants);
    }

    private static void AssertFields(Product product, Guid categoryId)
    {
        Assert.Equal("Phone", product.Title);
        Assert.Equal("phone", product.Slug);
        Assert.Equal("New text", product.Description);
        Assert.Equal("New brand", product.Brand);
        Assert.False(product.IsActive);
        Assert.Equal(categoryId, product.CategoryId);
    }

    private UpdateProductDto CreateUpdate(List<UpdateProductMediaDto> media, List<UpdateProductVariantDto> variants) =>
        new("Laptop", "laptop", "Text", "Brand", true, _category.Id, media, variants);

    private static UpdateProductVariantDto ToUpdate(ProductVariant variant) =>
        new(variant.Id, variant.Sku, variant.BasePrice, variant.Gtin, [.. variant.Media.Select(ToUpdate)], []);

    private static UpdateProductMediaDto ToUpdate(ProductMedia media) =>
        new(media.Id, media.Url, media.AltText, media.Type, media.DisplayOrder, media.IsPrimary);

    private static UpdateProductMediaDto NewPhoto(string url) => new(Guid.Empty, url, null, MediaType.Image, 1, false);
}