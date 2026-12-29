namespace ECommerce.Catalog.Test.DataTests;

// Every test starts with an empty change tracker, so the interceptor has to find the related data itself
public sealed class OutboxInterceptorRelatedEntitiesTests : IDisposable
{
    private readonly MainDbContext _dbContext;

    private readonly Category _electronics = new() { Name = "Electronics", Slug = "electronics" };
    private readonly Category _books = new() { Name = "Books", Slug = "books" };
    private readonly VariantAttributeModel _red = new() { Name = "Color", Value = "Red" };
    private readonly VariantAttributeModel _large = new() { Name = "Size", Value = "Large" };
    private readonly Product _laptop;
    private readonly Product _novel;
    private readonly ProductVariant _firstVariant;
    private readonly ProductVariant _secondVariant;
    private readonly ProductMedia _productMedia = new() { Url = "product.png" };
    private readonly ProductMedia _variantMedia = new() { Url = "variant.png" };

    public OutboxInterceptorRelatedEntitiesTests()
    {
        Mock<IGuidGenerator> guidGeneratorMock = new();
        guidGeneratorMock.Setup(x => x.NewV4()).Returns(Guid.NewGuid);
        guidGeneratorMock.Setup(x => x.NewV7()).Returns(Guid.CreateVersion7);

        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .AddInterceptors(new OutboxInterceptor(new FakeTimeProvider(), guidGeneratorMock.Object))
            .Options;

        _dbContext = new MainDbContext(options);

        _firstVariant = new ProductVariant
        {
            Sku = "SKU-1",
            BasePrice = 100m,
            Media = [_variantMedia],
            VariantAttributes = [new ProductVariantAttributeModel { AttributeId = _red.Id }]
        };
        _secondVariant = new ProductVariant { Sku = "SKU-2", BasePrice = 200m };

        _laptop = new Product
        {
            Title = "Laptop",
            Slug = "laptop",
            CategoryId = _electronics.Id,
            Media = [_productMedia],
            Variants = [_firstVariant, _secondVariant]
        };
        _laptop.LinkVariantMedia();

        _novel = new Product { Title = "Novel", Slug = "novel", CategoryId = _books.Id };

        _dbContext.AddRange(_electronics, _books, _red, _large, _laptop, _novel);
        _dbContext.SaveChanges();

        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
    }

    public void Dispose() => _dbContext.Dispose();

    // --- Several events from one save ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TitleAndPriceChangeGenerateBothEvents(bool isAsync)
    {
        // Arrange
        Product product = await LoadProductAsync(_laptop.Id);
        product.Title = "Updated Laptop";
        product.Variants.Single(x => x.Id == _firstVariant.Id).BasePrice = 150m;

        // Act
        List<EventMessage> messages = await SaveAndGetMessagesAsync(isAsync);

        // Assert
        Assert.Equal([nameof(ProductPriceChanged), nameof(ProductUpdated)], GetEventTypes(messages));
        Assert.All(messages, x => Assert.Equal(_laptop.Id.ToString(), x.Key));

        ProductUpdated updated = GetPayloads<ProductUpdated>(messages).Single();
        Assert.Equal("Updated Laptop", updated.Title);
        Assert.Equal(150m, updated.Variants.Single(x => x.Id == _firstVariant.Id).BasePrice);
        Assert.Equal(150m, GetPayloads<ProductPriceChanged>(messages).Single().NewPrice);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoPriceChangesGenerateTwoPriceEventsAndOneUpdate(bool isAsync)
    {
        // Arrange
        foreach (ProductVariant variant in await _dbContext.ProductVariants.ToListAsync(CancellationToken.None))
        {
            variant.BasePrice += 50m;
        }

        // Act
        List<EventMessage> messages = await SaveAndGetMessagesAsync(isAsync);

        // Assert
        Assert.Equal([nameof(ProductPriceChanged), nameof(ProductPriceChanged), nameof(ProductUpdated)], GetEventTypes(messages));

        Dictionary<Guid, decimal> prices = GetPayloads<ProductPriceChanged>(messages).ToDictionary(x => x.VariantId, x => x.NewPrice);
        Assert.Equal(150m, prices[_firstVariant.Id]);
        Assert.Equal(250m, prices[_secondVariant.Id]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SeveralRelatedChangesGenerateOneUpdate(bool isAsync)
    {
        // Arrange
        (await _dbContext.ProductVariants.SingleAsync(x => x.Id == _firstVariant.Id, CancellationToken.None)).Sku = "SKU-1B";
        (await _dbContext.ProductMedia.SingleAsync(x => x.Id == _productMedia.Id, CancellationToken.None)).Url = "new.png";
        (await _dbContext.Categories.SingleAsync(x => x.Id == _electronics.Id, CancellationToken.None)).Name = "Tech";

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Contains(updated.Variants, x => x.Sku == "SKU-1B");
        Assert.Equal("new.png", Assert.Single(updated.Media).Url);
        Assert.Equal("Tech", updated.Category?.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingProductGeneratesOnlyProductDeleted(bool isAsync)
    {
        // Arrange
        _dbContext.Products.Remove(await LoadProductAsync(_laptop.Id));

        // Act
        List<EventMessage> messages = await SaveAndGetMessagesAsync(isAsync);

        // Assert
        EventMessage message = Assert.Single(messages);
        Assert.Equal(nameof(ProductDeleted), message.EventType);
        Assert.Equal(_laptop.Id.ToString(), message.Key);
    }

    // --- Category and attributes when only their IDs are set, as the API does ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProductCreatedContainsCategoryAndAttributes(bool isAsync)
    {
        // Arrange
        _dbContext.Products.Add(new Product
        {
            Title = "Phone",
            Slug = "phone",
            CategoryId = _electronics.Id,
            Variants = [new ProductVariant { Sku = "SKU-3", VariantAttributes = [new ProductVariantAttributeModel { AttributeId = _red.Id }] }]
        });

        // Act
        List<EventMessage> messages = await SaveAndGetMessagesAsync(isAsync);

        // Assert
        Assert.Equal([nameof(ProductCreated)], GetEventTypes(messages));

        ProductCreated created = GetPayloads<ProductCreated>(messages).Single();
        Assert.Equal("Electronics", created.Category?.Name);
        Assert.Equal("Red", Assert.Single(Assert.Single(created.Variants).Attributes).Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProductUpdatedContainsNewCategoryAndAttributes(bool isAsync)
    {
        // Arrange
        Product product = await LoadProductAsync(_laptop.Id);
        product.CategoryId = _books.Id;
        product.Variants.Single(x => x.Id == _firstVariant.Id).VariantAttributes.Add(
            new ProductVariantAttributeModel { AttributeId = _large.Id });

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Equal("Books", updated.Category?.Name);
        Assert.Equal(["Large", "Red"], GetAttributeValues(updated, _firstVariant.Id));
    }

    // --- Changes to variants ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangingVariantGeneratesCompleteProductUpdated(bool isAsync)
    {
        // Arrange
        (await _dbContext.ProductVariants.SingleAsync(x => x.Id == _firstVariant.Id, CancellationToken.None)).Sku = "SKU-1B";

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        ProductVariantEventDto variant = updated.Variants.Single(x => x.Id == _firstVariant.Id);
        Assert.Equal("SKU-1B", variant.Sku);
        Assert.Equal("variant.png", Assert.Single(variant.Media).Url);
        Assert.Equal("Red", Assert.Single(variant.Attributes).Value);

        // The rest of the product was never loaded by the caller
        Assert.Equal("Laptop", updated.Title);
        Assert.Equal("Electronics", updated.Category?.Name);
        Assert.Equal("product.png", Assert.Single(updated.Media).Url);
        Assert.Equal(2, updated.Variants.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddingVariantGeneratesProductUpdated(bool isAsync)
    {
        // Arrange
        _dbContext.ProductVariants.Add(new ProductVariant { ProductId = _laptop.Id, Sku = "SKU-3" });

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Equal(["SKU-1", "SKU-2", "SKU-3"], updated.Variants.Select(x => x.Sku).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingVariantGeneratesProductUpdatedWithoutIt(bool isAsync)
    {
        // Arrange
        _dbContext.ProductVariants.Remove(
            await _dbContext.ProductVariants.SingleAsync(x => x.Id == _secondVariant.Id, CancellationToken.None));

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Equal(_firstVariant.Id, Assert.Single(updated.Variants).Id);
    }

    // --- Changes to media ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangingVariantMediaGeneratesProductUpdated(bool isAsync)
    {
        // Arrange
        (await _dbContext.ProductMedia.SingleAsync(x => x.Id == _variantMedia.Id, CancellationToken.None)).Url = "new.png";

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Equal("new.png", Assert.Single(updated.Variants.Single(x => x.Id == _firstVariant.Id).Media).Url);
        Assert.Equal("product.png", Assert.Single(updated.Media).Url);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddingMediaGeneratesProductUpdated(bool isAsync)
    {
        // Arrange
        _dbContext.ProductMedia.Add(new ProductMedia { ProductId = _laptop.Id, Url = "second.png" });

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Equal(["product.png", "second.png"], updated.Media.Select(x => x.Url).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingMediaGeneratesProductUpdatedWithoutIt(bool isAsync)
    {
        // Arrange
        _dbContext.ProductMedia.Remove(
            await _dbContext.ProductMedia.SingleAsync(x => x.Id == _productMedia.Id, CancellationToken.None));

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Empty(updated.Media);
    }

    // --- Changes to attributes ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinkingAttributeGeneratesProductUpdated(bool isAsync)
    {
        // Arrange
        _dbContext.Add(new ProductVariantAttributeModel { VariantId = _firstVariant.Id, AttributeId = _large.Id });

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Equal(["Large", "Red"], GetAttributeValues(updated, _firstVariant.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlinkingAttributeGeneratesProductUpdatedWithoutIt(bool isAsync)
    {
        // Arrange
        _dbContext.Remove(await _dbContext.Set<ProductVariantAttributeModel>().SingleAsync(CancellationToken.None));

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Empty(GetAttributeValues(updated, _firstVariant.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RenamingAttributeGeneratesProductUpdatedForProductsUsingIt(bool isAsync)
    {
        // Arrange
        (await _dbContext.VariantAttributes.SingleAsync(x => x.Id == _red.Id, CancellationToken.None)).Value = "Crimson";

        // Act
        ProductUpdated updated = await SaveAndGetSingleUpdateAsync(isAsync);

        // Assert
        Assert.Equal(["Crimson"], GetAttributeValues(updated, _firstVariant.Id));
    }

    // --- Changes to categories ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RenamingCategoryGeneratesProductUpdatedForEachOfItsProducts(bool isAsync)
    {
        // Arrange
        Product phone = new() { Title = "Phone", Slug = "phone", CategoryId = _electronics.Id };
        _dbContext.Products.Add(phone);
        await ClearMessagesAsync();

        (await _dbContext.Categories.SingleAsync(x => x.Id == _electronics.Id, CancellationToken.None)).Name = "Tech";

        // Act
        List<EventMessage> messages = await SaveAndGetMessagesAsync(isAsync);

        // Assert
        Assert.Equal([nameof(ProductUpdated), nameof(ProductUpdated)], GetEventTypes(messages));

        List<ProductUpdated> updates = GetPayloads<ProductUpdated>(messages);
        Assert.Equal(new HashSet<Guid> { _laptop.Id, phone.Id }, updates.Select(x => x.Id).ToHashSet());
        Assert.All(updates, x => Assert.Equal("Tech", x.Category?.Name));
    }

    // --- Changes that are not part of any product event ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangesOutsideTheEventDataGenerateNoEvents(bool isAsync)
    {
        // Arrange
        (await _dbContext.Categories.SingleAsync(x => x.Id == _electronics.Id, CancellationToken.None)).ParentCategoryId = _books.Id;
        (await _dbContext.ProductVariants.SingleAsync(x => x.Id == _firstVariant.Id, CancellationToken.None)).StockStatus = StockStatus.LowStock;
        _dbContext.Categories.Add(new Category { Name = "Toys", Slug = "toys" });
        _dbContext.VariantAttributes.Add(new VariantAttributeModel { Name = "Color", Value = "Blue" });

        // Act & Assert
        Assert.Empty(await SaveAndGetMessagesAsync(isAsync));
    }

    private Task<Product> LoadProductAsync(Guid id) =>
        _dbContext.Products.GetAllRelatedEntities().SingleAsync(x => x.Id == id, CancellationToken.None);

    private async Task ClearMessagesAsync()
    {
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();
    }

    private async Task<List<EventMessage>> SaveAndGetMessagesAsync(bool isAsync)
    {
        if (isAsync)
        {
            await _dbContext.SaveChangesAsync(CancellationToken.None);
        }
        else
        {
            _dbContext.SaveChanges();
        }

        return await _dbContext.EventMessages.AsNoTracking().ToListAsync(CancellationToken.None);
    }

    private async Task<ProductUpdated> SaveAndGetSingleUpdateAsync(bool isAsync)
    {
        EventMessage message = Assert.Single(await SaveAndGetMessagesAsync(isAsync));
        Assert.Equal(nameof(ProductUpdated), message.EventType);
        Assert.Equal(_laptop.Id.ToString(), message.Key);

        return GetPayloads<ProductUpdated>([message]).Single();
    }

    private static List<T> GetPayloads<T>(List<EventMessage> messages) =>
        [.. messages.Where(x => x.EventType == typeof(T).Name).Select(x => JsonSerializer.Deserialize<T>(x.Value)!)];

    private static IEnumerable<string> GetEventTypes(List<EventMessage> messages) =>
        messages.Select(x => x.EventType).Order(StringComparer.Ordinal);

    private static IEnumerable<string> GetAttributeValues(ProductUpdated updated, Guid variantId) =>
        updated.Variants.Single(x => x.Id == variantId).Attributes.Select(x => x.Value).Order(StringComparer.Ordinal);
}