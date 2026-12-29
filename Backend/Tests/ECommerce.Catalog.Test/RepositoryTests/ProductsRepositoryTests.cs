namespace ECommerce.Catalog.Test.RepositoryTests;

[Collection<PostgresCollection>]
public sealed class ProductsRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const decimal MinPrice = 0.01m;
    private const decimal MaxPrice = 1_000_000m;

    private readonly Category _laptops = new() { Name = "Laptops", Slug = "laptops" };
    private readonly Category _phones = new() { Name = "Phones", Slug = "phones" };
    private readonly VariantAttributeModel _red = new() { Name = "Color", Value = "Red" };
    private readonly VariantAttributeModel _blue = new() { Name = "Color", Value = "Blue" };

    private MainDbContext _dbContext = null!;
    private ProductsRepository _repository = null!;

    // Has a photo, and a variant with its own photo and an attribute
    private Product _laptop = null!;

    public async ValueTask InitializeAsync()
    {
        _dbContext = await postgres.CreateEmptyDatabaseAsync();
        _repository = CreateRepository(_dbContext);

        _dbContext.AddRange(_laptops, _phones, _red, _blue);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        _laptop = CreateProduct("laptop", [Photo("laptop")], [Variant("SKU-1", 10, [Photo("variant")], [_red.Id])]);
        await _repository.AddAsync(_laptop, CancellationToken.None);
        await _repository.AddAsync(CreateProduct("phone", [], [Variant("SKU-2")]), CancellationToken.None);
        _dbContext.ChangeTracker.Clear();
    }

    public ValueTask DisposeAsync() => _dbContext.DisposeAsync();

    // --- One happy flow per method ---

    [Fact]
    public async Task AddAsyncSavesProductWithVariantsAndMedia()
    {
        Product product = CreateProduct("tablet", [Photo("tablet")], [Variant("SKU-3", 20, [Photo("tablet-variant")], [_blue.Id])]);

        AssertProduct(await _repository.AddAsync(product, CancellationToken.None));
        AssertProduct(await GetStoredAsync(product.Id));

        static void AssertProduct(Product? saved)
        {
            ProductDto dto = saved!.ToDto();
            ProductVariantDto variant = Assert.Single(dto.Variants);

            Assert.Equal(("tablet", "Laptops"), (dto.Slug, dto.Category?.Name));
            Assert.Equal(Url("tablet"), Assert.Single(dto.Media).Url);
            Assert.Equal(("SKU-3", 20), (variant.Sku, variant.BasePrice));
            Assert.Equal(Url("tablet-variant"), Assert.Single(variant.Media).Url);
            Assert.Equal("Blue", Assert.Single(variant.Attributes).Value);
        }
    }

    [Fact]
    public async Task AddAsyncSavesProductWithoutVariantsAndMedia()
    {
        Product product = CreateProduct("tablet");

        await _repository.AddAsync(product, CancellationToken.None);

        Product stored = (await GetStoredAsync(product.Id))!;
        Assert.Empty(stored.Variants);
        Assert.Empty(stored.Media);
    }

    [Fact]
    public async Task GetAsyncReturnsProductWithAllRelatedEntities()
    {
        ProductDto dto = (await _repository.GetAsync(_laptop.Id, CancellationToken.None))!.ToDto();

        AssertLaptop(dto);
    }

    [Fact]
    public async Task GetAllAsyncReturnsPageWithAllRelatedEntities()
    {
        PagedResult<Product> page = await _repository.GetAllAsync(2, 1, CancellationToken.None);

        // Newest first, so the laptop is on the second page
        Assert.Equal((2, 2), (page.TotalCount, page.TotalPages));
        AssertLaptop(Assert.Single(page.Items).ToDto());
    }

    [Fact]
    public async Task UpdateAsyncSavesChangesToTheProductAndEverythingInIt()
    {
        UpdateProductDto dto = ToUpdate(_laptop);
        UpdateProductVariantDto variant = dto.ProductVariants.Single();

        Product updated = await UpdateAsync(_laptop.Version, dto with
        {
            Title = "New title",
            CategoryId = _phones.Id,
            ProductMedia = [dto.ProductMedia.Single() with { Url = Url("changed") }, ToUpdate(Photo("added"))],
            ProductVariants =
            [
                variant with { BasePrice = 15, Attributes = [_blue.Id] },
                new UpdateProductVariantDto(Guid.Empty, "SKU-3", 20, null, [], [_red.Id])
            ]
        });

        AssertProduct(updated);
        AssertProduct(await GetStoredAsync(_laptop.Id));

        static void AssertProduct(Product? saved)
        {
            ProductDto dto = saved!.ToDto();

            Assert.Equal(("New title", "Phones"), (dto.Title, dto.Category?.Name));
            Assert.Equal([Url("added"), Url("changed")], dto.Media.Select(x => x.Url).Order());
            Assert.Equal(["SKU-1 15 Blue", "SKU-3 20 Red"],
                dto.Variants.Select(x => $"{x.Sku} {x.BasePrice:0} {x.Attributes.Single().Value}").Order());
        }
    }

    [Fact]
    public async Task DeleteAsyncRemovesProductWithItsVariantsAndMedia()
    {
        Product? deleted = await _repository.DeleteAsync(_laptop.Id, _laptop.Version, CancellationToken.None);

        Assert.Equal("Laptops", deleted?.Category.Name);

        // Only the other product is left. Categories and attributes are not part of a product
        Assert.Equal("phone", (await _dbContext.Products.SingleAsync(CancellationToken.None)).Slug);
        Assert.Equal("SKU-2", (await _dbContext.ProductVariants.SingleAsync(CancellationToken.None)).Sku);
        Assert.Empty(await _dbContext.ProductMedia.ToListAsync(CancellationToken.None));
        Assert.Equal(2, await _dbContext.Categories.CountAsync(CancellationToken.None));
        Assert.Equal(2, await _dbContext.VariantAttributes.CountAsync(CancellationToken.None));
    }

    // --- Slug and category ---

    [Fact]
    public async Task AddAsyncFailsWhenSlugExists()
    {
        await AssertAddRejectedAsync("IX_Products_Slug", CreateProduct("laptop"));
    }

    [Fact]
    public async Task UpdateAsyncFailsWhenSlugExists()
    {
        await AssertUpdateRejectedAsync("IX_Products_Slug", ToUpdate(_laptop) with { Slug = "phone" });
    }

    [Fact]
    public async Task AddAsyncFailsWithoutCategory()
    {
        Product product = CreateProduct("tablet");
        product.CategoryId = Guid.Empty;

        await AssertAddRejectedAsync("FK_Products_Categories_CategoryId", product);
    }

    // --- Media ---

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public async Task MediaOrderCannotBeNegative(int order, bool isValid)
    {
        Product product = CreateProduct("tablet", [Photo("tablet") with { DisplayOrder = order }]);

        await AssertAddAsync("CK_ProductMedia_DisplayOrder", product, isValid);
    }

    [Theory]
    [InlineData("https://cdn.example.com/a.jpg?size=large", true)]
    [InlineData("HTTP://EXAMPLE.COM", true)]
    [InlineData("a.jpg", false)]
    [InlineData("https://", false)]
    [InlineData("https://not a url", false)]
    [InlineData("ftp://example.com/a.jpg", false)]
    [InlineData("javascript:alert(1)", false)]
    public async Task MediaUrlMustBeFullWebUrl(string url, bool isValid)
    {
        Product product = CreateProduct("tablet", [Photo("tablet") with { Url = url }]);

        await AssertAddAsync("CK_ProductMedia_Url", product, isValid);
    }

    [Fact]
    public async Task MediaNeverMovesBetweenProductAndVariant()
    {
        UpdateProductDto dto = ToUpdate(_laptop);
        dto.ProductMedia.Add(ToUpdate(Photo("new-laptop")));
        dto.ProductVariants.Single().Media.Add(ToUpdate(Photo("new-variant")));

        await UpdateAsync(_laptop.Version, dto);

        ProductDto stored = (await GetStoredAsync(_laptop.Id))!.ToDto();
        Assert.Equal([Url("laptop"), Url("new-laptop")], stored.Media.Select(x => x.Url).Order());
        Assert.Equal([Url("new-variant"), Url("variant")], stored.Variants.Single().Media.Select(x => x.Url).Order());
    }

    // The database only unlinks the photos of a deleted variant, which would turn them into photos of the product
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsyncDeletesMediaRemovedFromVariant(bool isVariantRemoved)
    {
        UpdateProductDto dto = ToUpdate(_laptop);
        UpdateProductVariantDto variant = dto.ProductVariants.Single();

        await UpdateAsync(_laptop.Version, dto with { ProductVariants = isVariantRemoved ? [] : [variant with { Media = [] }] });

        Assert.Equal(Url("laptop"), (await _dbContext.ProductMedia.AsNoTracking().SingleAsync(CancellationToken.None)).Url);
    }

    // --- Variants ---

    [Fact]
    public async Task AddAsyncFailsWhenSkuExists()
    {
        await AssertAddRejectedAsync("IX_ProductVariants_Sku", CreateProduct("tablet", [], [Variant("SKU-1")]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsyncFailsWhenSkuExists(bool isNewVariant)
    {
        UpdateProductDto dto = ToUpdate(_laptop);
        UpdateProductVariantDto variant = dto.ProductVariants.Single();
        UpdateProductVariantDto duplicate = variant with { Sku = "SKU-2", Media = [] };

        await AssertUpdateRejectedAsync("IX_ProductVariants_Sku", dto with
        {
            ProductVariants = isNewVariant ? [variant, duplicate with { Id = Guid.Empty }] : [duplicate]
        });
    }

    public static TheoryData<decimal, bool> Prices => new()
    {
        { MinPrice, true },
        { MaxPrice, true },
        { 0, false },
        { -1, false },
        { MaxPrice + 0.01m, false }
    };

    [Theory]
    [MemberData(nameof(Prices))]
    public async Task VariantPriceMustBeWithinItsRange(decimal price, bool isValid)
    {
        await AssertAddAsync("CK_ProductVariants_BasePrice", CreateProduct("tablet", [], [Variant("SKU-3", price)]), isValid);
    }

    // --- Version ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsyncFailsWhenVersionIsMissingOrOutdated(bool isMissing)
    {
        await ChangeAsSomeoneElseAsync(x => x with { Title = "Their change" });

        await AssertConflictAsync(() =>
            UpdateAsync(isMissing ? Guid.Empty : _laptop.Version, ToUpdate(_laptop) with { Title = "My change" }));

        Assert.Equal("Their change", (await GetStoredAsync(_laptop.Id))?.Title);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsyncFailsWhenVersionIsMissingOrOutdated(bool isMissing)
    {
        await ChangeAsSomeoneElseAsync(x => x with { Title = "Their change" });

        await AssertConflictAsync(() =>
            _repository.DeleteAsync(_laptop.Id, isMissing ? Guid.Empty : _laptop.Version, CancellationToken.None));

        Assert.Equal("Their change", (await GetStoredAsync(_laptop.Id))?.Title);
    }

    // Requests only contain the version of the product, so changing a variant or photo must make that version outdated
    [Theory]
    [InlineData("change variant")]
    [InlineData("remove variant")]
    [InlineData("change photo")]
    [InlineData("remove photo")]
    [InlineData("delete product")]
    public async Task ChangedVariantOrMediaMakesProductVersionOutdated(string myChange)
    {
        await ChangeAsSomeoneElseAsync(x => x with
        {
            ProductMedia = [x.ProductMedia.Single() with { Url = Url("theirs") }],
            ProductVariants = [x.ProductVariants.Single() with { BasePrice = 99 }]
        });

        Func<Task> action = myChange == "delete product"
            ? () => _repository.DeleteAsync(_laptop.Id, _laptop.Version, CancellationToken.None)
            : () => UpdateAsync(_laptop.Version, Change(ToUpdate(_laptop), myChange));

        await AssertConflictAsync(action);

        await AssertTheirChangesAreKeptAsync();
    }

    // Someone saves after we loaded the product, but before we save ours. The product itself is still the same
    [Theory]
    [InlineData("change variant")]
    [InlineData("remove variant")]
    [InlineData("change photo")]
    [InlineData("remove photo")]
    public async Task UpdateAsyncFailsWhenVariantOrMediaChangesAfterLoading(string myChange)
    {
        Product product = (await _repository.GetAsync(_laptop.Id, CancellationToken.None))!;
        Guid version = Guid.NewGuid();

        await _dbContext.ProductVariants.Where(x => x.Sku == "SKU-1").ExecuteUpdateAsync(
            x => x.SetProperty(v => v.BasePrice, 99).SetProperty(v => v.Version, version), CancellationToken.None);
        await _dbContext.ProductMedia.Where(x => x.ProductVariantId == null).ExecuteUpdateAsync(
            x => x.SetProperty(m => m.Url, Url("theirs")).SetProperty(m => m.Version, version), CancellationToken.None);

        product.Update(Change(ToUpdate(_laptop), myChange));
        await AssertConflictAsync(() => _repository.UpdateAsync(product, _laptop.Version, CancellationToken.None));

        await AssertTheirChangesAreKeptAsync();
    }

    // --- Related entities ---

    // EF links everything both ways, for example a photo back to its product and a category back to its products
    [Fact]
    public async Task RelatedEntitiesDoNotLoopBack()
    {
        AssertNothingRepeats(await _repository.GetAsync(_laptop.Id, CancellationToken.None));
        _dbContext.ChangeTracker.Clear();

        AssertNothingRepeats((await _repository.GetAllAsync(1, 10, CancellationToken.None)).Items.Single(x => x.Id == _laptop.Id));

        Product updated = await UpdateAsync(_laptop.Version, ToUpdate(_laptop));
        AssertNothingRepeats(updated);
        _dbContext.ChangeTracker.Clear();

        AssertNothingRepeats(await _repository.DeleteAsync(_laptop.Id, updated.Version, CancellationToken.None));

        void AssertNothingRepeats(Product? product)
        {
            string json = JsonSerializer.Serialize(product!.ToDto());
            Guid[] ids =
            [
                _laptop.Id, _laptops.Id, _red.Id, _laptop.Variants.Single().Id, .. _laptop.Media.Select(x => x.Id)
            ];

            Assert.Equal(6, ids.Length);
            Assert.All(ids, x => Assert.Equal(2, json.Split(x.ToString()).Length));
        }
    }

    [Fact]
    public async Task MissingProductIsNotFound()
    {
        Assert.Null(await _repository.GetAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await _repository.DeleteAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));
    }

    // --- Asserts ---

    private static void AssertLaptop(ProductDto dto)
    {
        ProductVariantDto variant = Assert.Single(dto.Variants);

        Assert.Equal(("laptop", "Laptops"), (dto.Slug, dto.Category?.Name));
        Assert.Equal(Url("laptop"), Assert.Single(dto.Media).Url);
        Assert.Equal(("SKU-1", 10), (variant.Sku, variant.BasePrice));
        Assert.Equal(Url("variant"), Assert.Single(variant.Media).Url);
        Assert.Equal("Red", Assert.Single(variant.Attributes).Value);
    }

    private async Task AssertAddAsync(string constraint, Product product, bool isValid)
    {
        if (!isValid)
        {
            await AssertAddRejectedAsync(constraint, product);
            return;
        }

        await _repository.AddAsync(product, CancellationToken.None);
        Assert.NotNull(await GetStoredAsync(product.Id));
    }

    private async Task AssertAddRejectedAsync(string constraint, Product product)
    {
        await PostgresFixture.AssertRejectedAsync(constraint, () => _repository.AddAsync(product, CancellationToken.None));

        Assert.Null(await GetStoredAsync(product.Id));
    }

    private async Task AssertUpdateRejectedAsync(string constraint, UpdateProductDto dto)
    {
        await PostgresFixture.AssertRejectedAsync(constraint, () => UpdateAsync(_laptop.Version, dto));

        AssertLaptop((await GetStoredAsync(_laptop.Id))!.ToDto());
    }

    private static Task AssertConflictAsync(Func<Task> action) => Assert.ThrowsAsync<DbUpdateConcurrencyException>(action);

    private async Task AssertTheirChangesAreKeptAsync()
    {
        ProductDto stored = (await GetStoredAsync(_laptop.Id))!.ToDto();

        Assert.Equal(99, Assert.Single(stored.Variants).BasePrice);
        Assert.Equal(Url("theirs"), Assert.Single(stored.Media).Url);
    }

    // --- Helpers ---

    // The same steps as in ProductService
    private async Task<Product> UpdateAsync(Guid version, UpdateProductDto dto)
    {
        Product product = (await _repository.GetAsync(_laptop.Id, CancellationToken.None))!;
        product.Update(dto);

        return await _repository.UpdateAsync(product, version, CancellationToken.None);
    }

    private async Task ChangeAsSomeoneElseAsync(Func<UpdateProductDto, UpdateProductDto> change)
    {
        await using MainDbContext dbContext = postgres.CreateContext();
        ProductsRepository repository = CreateRepository(dbContext);

        Product product = (await repository.GetAsync(_laptop.Id, CancellationToken.None))!;
        product.Update(change(ToUpdate(product)));
        await repository.UpdateAsync(product, product.Version, CancellationToken.None);
    }

    private static UpdateProductDto Change(UpdateProductDto dto, string change)
    {
        return change switch
        {
            "change variant" => dto with { ProductVariants = [dto.ProductVariants.Single() with { BasePrice = 50 }] },
            "remove variant" => dto with { ProductVariants = [] },
            "change photo" => dto with { ProductMedia = [dto.ProductMedia.Single() with { Url = Url("mine") }] },
            "remove photo" => dto with { ProductMedia = [] },
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };
    }

    // Reads what is really in the database, not what the repository still has in memory
    private async Task<Product?> GetStoredAsync(Guid id)
    {
        await using MainDbContext dbContext = postgres.CreateContext();

        return await CreateRepository(dbContext).GetAsync(id, CancellationToken.None);
    }

    private static ProductsRepository CreateRepository(MainDbContext dbContext)
    {
        Mock<ILogger> logger = new();
        logger.Setup(x => x.ForContext<ProductsRepository>()).Returns(logger.Object);

        return new ProductsRepository(dbContext, logger.Object);
    }

    private Product CreateProduct(string slug, List<CreateProductMediaDto>? media = null, List<CreateProductVariantDto>? variants = null) =>
        new CreateProductDto(slug, slug, null, null, true, _laptops.Id, media ?? [], variants ?? []).ToModel();

    private static CreateProductVariantDto Variant(
        string sku, decimal price = 10, List<CreateProductMediaDto>? media = null, List<Guid>? attributes = null) =>
        new(sku, price, null, media ?? [], attributes ?? []);

    private static CreateProductMediaDto Photo(string name) => new(Url(name), null, MediaType.Image, 0, false);

    private static string Url(string name) => $"https://cdn.example.com/{name}.jpg";

    private static UpdateProductDto ToUpdate(Product product) =>
        new(product.Title, product.Slug, product.Description, product.Brand, product.IsActive, product.CategoryId,
            [.. product.Media.Where(x => x.ProductVariantId is null).Select(ToUpdate)],
            [.. product.Variants.Select(x => new UpdateProductVariantDto(
                x.Id, x.Sku, x.BasePrice, x.Gtin, [.. x.Media.Select(ToUpdate)], [.. x.VariantAttributes.Select(a => a.AttributeId)]))]);

    private static UpdateProductMediaDto ToUpdate(ProductMedia media) =>
        new(media.Id, media.Url, media.AltText, media.Type, media.DisplayOrder, media.IsPrimary);

    private static UpdateProductMediaDto ToUpdate(CreateProductMediaDto media) =>
        new(Guid.Empty, media.Url, media.AltText, media.Type, media.DisplayOrder, media.IsPrimary);
}