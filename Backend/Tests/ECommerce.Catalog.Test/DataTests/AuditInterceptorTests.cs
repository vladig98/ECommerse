namespace ECommerce.Catalog.Test.DataTests;

public sealed class AuditInterceptorTests : IDisposable
{
    private readonly MainDbContext _dbContext;

    private readonly Mock<IGuidGenerator> guidGeneratorMock = new();
    private readonly FakeTimeProvider timeProvider = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

    public AuditInterceptorTests()
    {
        guidGeneratorMock.Setup(x => x.NewV4()).Returns(Guid.NewGuid);
        guidGeneratorMock.Setup(x => x.NewV7()).Returns(Guid.CreateVersion7);

        // Explicitly register the interceptor under test
        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .AddInterceptors(new AuditInterceptor(timeProvider, guidGeneratorMock.Object))
            .Options;

        _dbContext = new MainDbContext(options);
    }

    public void Dispose() => _dbContext.Dispose();

    // --- SavingChangesAsync Tests ---

    [Fact]
    public async Task SavingChangesAsyncSetsAuditPropertiesOnAddedEntity()
    {
        // Arrange
        Guid expectedVersion = Guid.NewGuid();
        DateTime expectedTime = timeProvider.GetUtcNow().UtcDateTime;

        guidGeneratorMock.Setup(x => x.NewV4()).Returns(expectedVersion);

        Category newCategory = new()
        {
            Name = "Test",
            Slug = "test",
            CreatedAt = DateTime.MinValue,
            UpdatedAt = DateTime.MinValue,
            Version = Guid.Empty
        };

        Guid expectedId = newCategory.Id;

        _dbContext.Categories.Add(newCategory);

        // Act
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.NotEqual(Guid.Empty, expectedId);
        Assert.Equal(expectedId, newCategory.Id); // Id MUST NOT be replaced on save
        Assert.Equal(expectedVersion, newCategory.Version);
        Assert.Equal(expectedTime, newCategory.CreatedAt);
        Assert.Equal(expectedTime, newCategory.UpdatedAt);
    }

    [Fact]
    public async Task SavingChangesAsyncUpdatesAuditPropertiesOnModifiedEntity()
    {
        // Arrange
        Guid updatedVersion = Guid.NewGuid();
        guidGeneratorMock.SetupSequence(x => x.NewV4())
            .Returns(Guid.NewGuid())
            .Returns(updatedVersion);

        Category category = new() { Name = "Test", Slug = "test" };
        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        DateTime originalCreatedAt = category.CreatedAt;
        Guid originalId = category.Id;

        timeProvider.Advance(TimeSpan.FromMinutes(5));

        // Act
        category.Name = "Updated Test";
        _dbContext.Categories.Update(category);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Equal(originalCreatedAt, category.CreatedAt); // CreatedAt MUST NOT change
        Assert.Equal(originalId, category.Id); // Id MUST NOT change
        Assert.Equal(originalCreatedAt.AddMinutes(5), category.UpdatedAt); // UpdatedAt MUST change
        Assert.Equal(updatedVersion, category.Version); // Version MUST change
    }

    [Fact]
    public async Task SavingChangesAsyncChangesOnlyAuditPropertiesOnAddedEntity()
    {
        // Arrange
        Product product = CreateProduct();
        _dbContext.Products.Add(product);

        Dictionary<string, object?> before = GetPropertyValues(product);

        // Act
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Equal(
            [nameof(Product.CreatedAt), nameof(Product.UpdatedAt), nameof(Product.Version)],
            GetChangedProperties(before, product));
    }

    [Fact]
    public async Task SavingChangesAsyncChangesOnlyUpdatedAtAndVersionOnModifiedEntity()
    {
        // Arrange
        Product product = CreateProduct();
        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        timeProvider.Advance(TimeSpan.FromMinutes(5));
        product.Title = "Updated Laptop";

        // Taken after the edit, so only changes made during the save are detected
        Dictionary<string, object?> before = GetPropertyValues(product);

        // Act
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Equal(
            [nameof(Product.UpdatedAt), nameof(Product.Version)],
            GetChangedProperties(before, product));
    }

    [Fact]
    public async Task SavingChangesAsyncGracefullyHandlesNullContext()
    {
        // Arrange
        AuditInterceptor interceptor = new(timeProvider, guidGeneratorMock.Object);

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
    public void SavingChangesSetsAuditPropertiesOnAddedEntity()
    {
        // Arrange
        Guid expectedVersion = Guid.NewGuid();
        DateTime expectedTime = timeProvider.GetUtcNow().UtcDateTime;

        guidGeneratorMock.Setup(x => x.NewV4()).Returns(expectedVersion);

        Category newCategory = new()
        {
            Name = "Test",
            Slug = "test",
            CreatedAt = DateTime.MinValue,
            UpdatedAt = DateTime.MinValue,
            Version = Guid.Empty
        };

        Guid expectedId = newCategory.Id;

        _dbContext.Categories.Add(newCategory);

        // Act
        _dbContext.SaveChanges();

        // Assert
        Assert.NotEqual(Guid.Empty, expectedId);
        Assert.Equal(expectedId, newCategory.Id); // Id MUST NOT be replaced on save
        Assert.Equal(expectedVersion, newCategory.Version);
        Assert.Equal(expectedTime, newCategory.CreatedAt);
        Assert.Equal(expectedTime, newCategory.UpdatedAt);
    }

    [Fact]
    public void SavingChangesUpdatesAuditPropertiesOnModifiedEntity()
    {
        // Arrange
        Guid updatedVersion = Guid.NewGuid();
        guidGeneratorMock.SetupSequence(x => x.NewV4())
            .Returns(Guid.NewGuid())
            .Returns(updatedVersion);

        Category category = new() { Name = "Test", Slug = "test" };
        _dbContext.Categories.Add(category);
        _dbContext.SaveChanges();

        DateTime originalCreatedAt = category.CreatedAt;
        Guid originalId = category.Id;

        timeProvider.Advance(TimeSpan.FromMinutes(5));

        // Act
        category.Name = "Updated Test";
        _dbContext.Categories.Update(category);
        _dbContext.SaveChanges();

        // Assert
        Assert.Equal(originalCreatedAt, category.CreatedAt); // CreatedAt MUST NOT change
        Assert.Equal(originalId, category.Id); // Id MUST NOT change
        Assert.Equal(originalCreatedAt.AddMinutes(5), category.UpdatedAt); // UpdatedAt MUST change
        Assert.Equal(updatedVersion, category.Version); // Version MUST change
    }

    [Fact]
    public void SavingChangesChangesOnlyAuditPropertiesOnAddedEntity()
    {
        // Arrange
        Product product = CreateProduct();
        _dbContext.Products.Add(product);

        Dictionary<string, object?> before = GetPropertyValues(product);

        // Act
        _dbContext.SaveChanges();

        // Assert
        Assert.Equal(
            [nameof(Product.CreatedAt), nameof(Product.UpdatedAt), nameof(Product.Version)],
            GetChangedProperties(before, product));
    }

    [Fact]
    public void SavingChangesChangesOnlyUpdatedAtAndVersionOnModifiedEntity()
    {
        // Arrange
        Product product = CreateProduct();
        _dbContext.Products.Add(product);
        _dbContext.SaveChanges();

        timeProvider.Advance(TimeSpan.FromMinutes(5));
        product.Title = "Updated Laptop";

        // Taken after the edit, so only changes made during the save are detected
        Dictionary<string, object?> before = GetPropertyValues(product);

        // Act
        _dbContext.SaveChanges();

        // Assert
        Assert.Equal(
            [nameof(Product.UpdatedAt), nameof(Product.Version)],
            GetChangedProperties(before, product));
    }

    [Fact]
    public void SavingChangesGracefullyHandlesNullContext()
    {
        // Arrange
        AuditInterceptor interceptor = new(timeProvider, guidGeneratorMock.Object);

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

    // Every property has a value, so a property that gets cleared is detected too
    private static Product CreateProduct()
    {
        Category category = new() { Name = "Laptops", Slug = "laptops" };

        return new Product
        {
            Title = "Laptop",
            Slug = "laptop",
            Description = "A laptop",
            Brand = "Brand",
            IsActive = true,
            CategoryId = category.Id,
            Category = category
        };
    }

    private static Dictionary<string, object?> GetPropertyValues(BaseModel entity) =>
        entity.GetType().GetProperties().ToDictionary(x => x.Name, x => x.GetValue(entity));

    private static IEnumerable<string> GetChangedProperties(Dictionary<string, object?> before, BaseModel entity) =>
        GetPropertyValues(entity)
            .Where(x => !Equals(x.Value, before[x.Key]))
            .Select(x => x.Key)
            .Order(StringComparer.Ordinal);
}