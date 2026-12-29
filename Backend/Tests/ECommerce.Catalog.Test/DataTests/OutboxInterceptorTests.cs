namespace ECommerce.Catalog.Test.DataTests;

public sealed class OutboxInterceptorTests : IDisposable
{
    private readonly MainDbContext _dbContext;

    private readonly Mock<IGuidGenerator> guidGeneratorMock = new();
    private readonly FakeTimeProvider timeProvider = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

    public OutboxInterceptorTests()
    {
        guidGeneratorMock.Setup(x => x.NewV4()).Returns(Guid.NewGuid);
        guidGeneratorMock.Setup(x => x.NewV7()).Returns(Guid.CreateVersion7);

        // Explicitly register the interceptor under test
        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .AddInterceptors(new OutboxInterceptor(timeProvider, guidGeneratorMock.Object))
            .Options;

        _dbContext = new MainDbContext(options);
    }

    public void Dispose() => _dbContext.Dispose();

    // --- SavingChangesAsync Tests ---

    [Fact]
    public async Task SavingChangesAsyncGeneratesProductCreatedEventWhenProductAdded()
    {
        // Arrange
        Guid expectedId = Guid.CreateVersion7();
        Guid expectedVersion = Guid.NewGuid();
        DateTime expectedTime = timeProvider.GetUtcNow().UtcDateTime;

        guidGeneratorMock.Setup(x => x.NewV7()).Returns(expectedId);
        guidGeneratorMock.Setup(x => x.NewV4()).Returns(expectedVersion);

        Category category = new() { Id = Guid.NewGuid(), Name = "Electronics", Slug = "electronics" };
        Product product = new() { Id = Guid.NewGuid(), Title = "Laptop", Slug = "laptop", Category = category };

        _dbContext.Categories.Add(category);
        _dbContext.Products.Add(product);

        // Act
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        EventMessage outboxMessage = Assert.Single(await _dbContext.EventMessages.ToListAsync(CancellationToken.None));
        Assert.Equal(product.Id.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductCreated), outboxMessage.EventType);
        Assert.Contains("Laptop", outboxMessage.Value, StringComparison.Ordinal);
        Assert.Equal(expectedId, outboxMessage.Id);
        Assert.Equal(expectedVersion, outboxMessage.Version);
        Assert.Equal(expectedTime, outboxMessage.CreatedAt);
        Assert.Equal(expectedTime, outboxMessage.UpdatedAt);
    }

    [Fact]
    public async Task SavingChangesAsyncGeneratesProductUpdatedEventWhenProductModified()
    {
        // Arrange
        Category category = new() { Id = Guid.NewGuid(), Name = "Electronics", Slug = "electronics" };
        Product product = new() { Id = Guid.NewGuid(), Title = "Laptop", Slug = "laptop", Category = category };

        _dbContext.Categories.Add(category);
        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Clear initial outbox messages generated from the Add
        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Act
        product.Title = "Updated Laptop";
        _dbContext.Products.Update(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        EventMessage outboxMessage = Assert.Single(await _dbContext.EventMessages.ToListAsync(CancellationToken.None));
        Assert.Equal(product.Id.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductUpdated), outboxMessage.EventType);
        Assert.Contains("Updated Laptop", outboxMessage.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavingChangesAsyncGeneratesProductDeletedEventWhenProductDeleted()
    {
        // Arrange
        Category category = new() { Id = Guid.NewGuid(), Name = "Electronics", Slug = "electronics" };
        Product product = new() { Id = Guid.NewGuid(), Title = "Laptop", Slug = "laptop", Category = category };

        _dbContext.Categories.Add(category);
        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Clear initial outbox messages
        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Act
        _dbContext.Products.Remove(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        EventMessage outboxMessage = Assert.Single(await _dbContext.EventMessages.ToListAsync(CancellationToken.None));
        Assert.Equal(product.Id.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductDeleted), outboxMessage.EventType);
        ProductDeleted? payload = JsonSerializer.Deserialize<ProductDeleted>(outboxMessage.Value);
        Assert.NotNull(payload);
        Assert.Equal(product.Id, payload.Id);
    }

    [Fact]
    public async Task SavingChangesAsyncGeneratesProductPriceChangedEventWhenVariantPriceModified()
    {
        // Arrange
        ProductVariant variant = new() { Id = Guid.NewGuid(), ProductId = Guid.NewGuid(), Sku = "SKU-1", BasePrice = 100m };
        _dbContext.ProductVariants.Add(variant);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Act
        variant.BasePrice = 150m; // Change the price
        _dbContext.ProductVariants.Update(variant);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        EventMessage outboxMessage = Assert.Single(await _dbContext.EventMessages.ToListAsync(CancellationToken.None));
        Assert.Equal(variant.ProductId.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductPriceChanged), outboxMessage.EventType);
        ProductPriceChanged? payload = JsonSerializer.Deserialize<ProductPriceChanged>(outboxMessage.Value);
        Assert.NotNull(payload);
        Assert.Equal(150m, payload.NewPrice);
    }

    [Fact]
    public async Task SavingChangesAsyncIgnoresVariantModificationIfPriceDidNotChange()
    {
        // Arrange
        ProductVariant variant = new() { Id = Guid.NewGuid(), ProductId = Guid.NewGuid(), Sku = "SKU-1", BasePrice = 100m, StockStatus = StockStatus.InStock };
        _dbContext.ProductVariants.Add(variant);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Act
        variant.StockStatus = StockStatus.OutOfStock; // Change something OTHER than price
        _dbContext.ProductVariants.Update(variant);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Empty(await _dbContext.EventMessages.ToListAsync(CancellationToken.None)); // Price didn't change, so no event should be emitted
    }

    [Fact]
    public async Task SavingChangesAsyncGracefullyHandlesNullContext()
    {
        // Arrange
        OutboxInterceptor interceptor = new(timeProvider, guidGeneratorMock.Object);

        // Pass null! for eventDefinition, messageGenerator, and context
        DbContextEventData eventData = new(
            eventDefinition: null!,
            messageGenerator: (_, _) => "Test",
            context: null);

        // Act & Assert
        // Should return cleanly without throwing NullReferenceException
        InterceptionResult<int> result = await interceptor.SavingChangesAsync(eventData, default, CancellationToken.None);

        Assert.Equal(default, result);
    }

    // --- SavingChanges Tests ---

    [Fact]
    public void SavingChangesGeneratesProductCreatedEventWhenProductAdded()
    {
        // Arrange
        Guid expectedId = Guid.CreateVersion7();
        Guid expectedVersion = Guid.NewGuid();
        DateTime expectedTime = timeProvider.GetUtcNow().UtcDateTime;

        guidGeneratorMock.Setup(x => x.NewV7()).Returns(expectedId);
        guidGeneratorMock.Setup(x => x.NewV4()).Returns(expectedVersion);

        Category category = new() { Id = Guid.NewGuid(), Name = "Electronics", Slug = "electronics" };
        Product product = new() { Id = Guid.NewGuid(), Title = "Laptop", Slug = "laptop", Category = category };

        _dbContext.Categories.Add(category);
        _dbContext.Products.Add(product);

        // Act
        _dbContext.SaveChanges();

        // Assert
        EventMessage outboxMessage = Assert.Single(_dbContext.EventMessages.ToList());
        Assert.Equal(product.Id.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductCreated), outboxMessage.EventType);
        Assert.Contains("Laptop", outboxMessage.Value, StringComparison.Ordinal);
        Assert.Equal(expectedId, outboxMessage.Id);
        Assert.Equal(expectedVersion, outboxMessage.Version);
        Assert.Equal(expectedTime, outboxMessage.CreatedAt);
        Assert.Equal(expectedTime, outboxMessage.UpdatedAt);
    }

    [Fact]
    public void SavingChangesGeneratesProductUpdatedEventWhenProductModified()
    {
        // Arrange
        Category category = new() { Id = Guid.NewGuid(), Name = "Electronics", Slug = "electronics" };
        Product product = new() { Id = Guid.NewGuid(), Title = "Laptop", Slug = "laptop", Category = category };

        _dbContext.Categories.Add(category);
        _dbContext.Products.Add(product);
        _dbContext.SaveChanges();

        // Clear initial outbox messages generated from the Add
        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        _dbContext.SaveChanges();

        // Act
        product.Title = "Updated Laptop";
        _dbContext.Products.Update(product);
        _dbContext.SaveChanges();

        // Assert
        EventMessage outboxMessage = Assert.Single(_dbContext.EventMessages.ToList());
        Assert.Equal(product.Id.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductUpdated), outboxMessage.EventType);
        Assert.Contains("Updated Laptop", outboxMessage.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void SavingChangesGeneratesProductDeletedEventWhenProductDeleted()
    {
        // Arrange
        Category category = new() { Id = Guid.NewGuid(), Name = "Electronics", Slug = "electronics" };
        Product product = new() { Id = Guid.NewGuid(), Title = "Laptop", Slug = "laptop", Category = category };

        _dbContext.Categories.Add(category);
        _dbContext.Products.Add(product);
        _dbContext.SaveChanges();

        // Clear initial outbox messages
        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        _dbContext.SaveChanges();

        // Act
        _dbContext.Products.Remove(product);
        _dbContext.SaveChanges();

        // Assert
        EventMessage outboxMessage = Assert.Single(_dbContext.EventMessages.ToList());
        Assert.Equal(product.Id.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductDeleted), outboxMessage.EventType);
        ProductDeleted? payload = JsonSerializer.Deserialize<ProductDeleted>(outboxMessage.Value);
        Assert.NotNull(payload);
        Assert.Equal(product.Id, payload.Id);
    }

    [Fact]
    public void SavingChangesGeneratesProductPriceChangedEventWhenVariantPriceModified()
    {
        // Arrange
        ProductVariant variant = new() { Id = Guid.NewGuid(), ProductId = Guid.NewGuid(), Sku = "SKU-1", BasePrice = 100m };
        _dbContext.ProductVariants.Add(variant);
        _dbContext.SaveChanges();

        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        _dbContext.SaveChanges();

        // Act
        variant.BasePrice = 150m; // Change the price
        _dbContext.ProductVariants.Update(variant);
        _dbContext.SaveChanges();

        // Assert
        EventMessage outboxMessage = Assert.Single(_dbContext.EventMessages.ToList());
        Assert.Equal(variant.ProductId.ToString(), outboxMessage.Key);
        Assert.Equal(nameof(ProductPriceChanged), outboxMessage.EventType);
        ProductPriceChanged? payload = JsonSerializer.Deserialize<ProductPriceChanged>(outboxMessage.Value);
        Assert.NotNull(payload);
        Assert.Equal(150m, payload.NewPrice);
    }

    [Fact]
    public void SavingChangesIgnoresVariantModificationIfPriceDidNotChange()
    {
        // Arrange
        ProductVariant variant = new() { Id = Guid.NewGuid(), ProductId = Guid.NewGuid(), Sku = "SKU-1", BasePrice = 100m, StockStatus = StockStatus.InStock };
        _dbContext.ProductVariants.Add(variant);
        _dbContext.SaveChanges();

        _dbContext.EventMessages.RemoveRange(_dbContext.EventMessages);
        _dbContext.SaveChanges();

        // Act
        variant.StockStatus = StockStatus.OutOfStock; // Change something OTHER than price
        _dbContext.ProductVariants.Update(variant);
        _dbContext.SaveChanges();

        // Assert
        Assert.Empty(_dbContext.EventMessages.ToList()); // Price didn't change, so no event should be emitted
    }

    [Fact]
    public void SavingChangesGracefullyHandlesNullContext()
    {
        // Arrange
        OutboxInterceptor interceptor = new(timeProvider, guidGeneratorMock.Object);

        // Pass null! for eventDefinition, messageGenerator, and context
        DbContextEventData eventData = new(
            eventDefinition: null!,
            messageGenerator: (_, _) => "Test",
            context: null);

        // Act & Assert
        // Should return cleanly without throwing NullReferenceException
        InterceptionResult<int> result = interceptor.SavingChanges(eventData, default);

        Assert.Equal(default, result);
    }
}