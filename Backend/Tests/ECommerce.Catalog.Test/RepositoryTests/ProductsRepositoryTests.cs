namespace ECommerce.Catalog.Test.RepositoryTests;

public sealed class ProductsRepositoryTests : IDisposable
{
    private readonly MainDbContext _dbContext;
    private readonly Mock<ILogger> _loggerMock;
    private readonly ProductsRepository _productsRepository;

    public ProductsRepositoryTests()
    {
        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _dbContext = new MainDbContext(options);
        _loggerMock = new Mock<ILogger>();
        _loggerMock.Setup(x => x.ForContext<ProductsRepository>()).Returns(_loggerMock.Object);
        _productsRepository = new ProductsRepository(_dbContext, _loggerMock.Object);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task TestAddAsyncSuccessfullyInsertsProduct()
    {
        // Arrange
        Guid categoryId = Guid.NewGuid();
        _dbContext.Categories.Add(new Category { Id = categoryId, Name = "Test Category", Slug = "test-category" });
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        Guid id = Guid.NewGuid();
        Product product = new() { Id = id, Title = "Gaming Laptop", Slug = "gaming-laptop", CategoryId = categoryId };

        // Act
        Product created = await _productsRepository.AddAsync(product, CancellationToken.None);

        // Assert
        Assert.NotNull(created);
        Assert.Equal(id, created.Id);
        Assert.Equal("Gaming Laptop", created.Title);
        Assert.Equal(1, _dbContext.Products.Count());
    }

    [Fact]
    public async Task TestDeleteAsyncSuccessfullyRemovesProduct()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        Guid version = Guid.NewGuid();
        Guid categoryId = Guid.NewGuid();

        _dbContext.Categories.Add(new Category { Id = categoryId, Name = "Test Category", Slug = "test-category" });
        Product product = new() { Id = id, Title = "Laptop", Slug = "laptop", CategoryId = categoryId, Version = version };

        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Act
        Product? deleted = await _productsRepository.DeleteAsync(id, version, CancellationToken.None);

        // Assert
        Assert.NotNull(deleted);
        Assert.Equal(id, deleted.Id);
        Assert.Equal(0, _dbContext.Products.Count());
    }

    [Fact]
    public async Task TestDeleteAsyncReturnsNullIfNotFound()
    {
        // Arrange
        Guid nonExistentId = Guid.NewGuid();

        // Act
        Product? deleted = await _productsRepository.DeleteAsync(nonExistentId, Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.Null(deleted);
        Assert.Equal(0, _dbContext.Products.Count());
    }

    [Fact]
    public async Task TestUpdateAsyncForcesModifiedStateAndSaves()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        Guid version = Guid.NewGuid();
        Guid categoryId = Guid.NewGuid();

        _dbContext.Categories.Add(new Category { Id = categoryId, Name = "Test Category", Slug = "test-category" });
        Product product = new() { Id = id, Title = "Old Title", Slug = "old-slug", CategoryId = categoryId, Version = version };

        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Simulate fetching the product
        Product trackedProduct = (await _productsRepository.GetAsync(id, CancellationToken.None))!;
        trackedProduct.Title = "New Title";

        // Act - No assignment, just await
        await _productsRepository.UpdateAsync(trackedProduct, version, CancellationToken.None);

        // Assert - Assert against the trackedProduct reference
        Assert.Equal("New Title", trackedProduct.Title);

        Product? dbRecord = await _dbContext.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, CancellationToken.None);
        Assert.NotNull(dbRecord);
        Assert.Equal("New Title", dbRecord.Title);

        // Verify the logger was called indicating the update execution
        _loggerMock.Verify(
            x => x.Debug(It.Is<string>(s => s.Contains("Executing UPDATE")), It.IsAny<Guid>()),
            Times.Once);
    }

    [Fact]
    public async Task TestGetAsyncReturnsProductWithDeepRelations()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        Guid categoryId = Guid.NewGuid();
        Guid variantId = Guid.NewGuid();
        Guid attributeId = Guid.NewGuid();

        _dbContext.Categories.Add(new Category { Id = categoryId, Name = "Test Category", Slug = "test-category" });
        _dbContext.VariantAttributes.Add(new VariantAttributeModel { Id = attributeId, Name = "Color", Value = "Obsidian Black" });

        Product product = new() { Id = id, Title = "Laptop", Slug = "laptop", CategoryId = categoryId };

        // Wire up the deep relations
        ProductVariant variant = new() { Id = variantId, ProductId = id, Sku = "LAP-123", BasePrice = 1999.99m };
        variant.VariantAttributes.Add(new ProductVariantAttributeModel { VariantId = variantId, AttributeId = attributeId });
        product.Variants.Add(variant);

        product.Media.Add(new ProductMedia { Id = Guid.NewGuid(), ProductId = id, Url = "https://cdn.example.com/laptop.png" });

        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Critical: Clear the tracker so EF Core is forced to execute the Includes from the DB!
        _dbContext.ChangeTracker.Clear();

        // Act
        Product? result = await _productsRepository.GetAsync(id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(id, result.Id);

        // Check Category
        Assert.NotNull(result.Category);
        Assert.Equal("Test Category", result.Category.Name);

        // Check Media
        Assert.Single(result.Media);
        Assert.Equal("https://cdn.example.com/laptop.png", result.Media.First().Url);

        // Check Variants & Attributes
        Assert.Single(result.Variants);
        Assert.Equal("LAP-123", result.Variants.First().Sku);

        Assert.Single(result.Variants.First().VariantAttributes);
        Assert.NotNull(result.Variants.First().VariantAttributes.First().Attribute);
        Assert.Equal("Obsidian Black", result.Variants.First().VariantAttributes.First().Attribute.Value);
    }

    [Fact]
    public async Task TestGetAsyncReturnsNullIfNotFound()
    {
        // Arrange
        Guid nonExistentId = Guid.NewGuid();

        // Act
        Product? result = await _productsRepository.GetAsync(nonExistentId, CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task TestGetAllAsyncReturnsPaginatedResults()
    {
        // Arrange
        Guid categoryId = Guid.NewGuid();
        _dbContext.Categories.Add(new Category { Id = categoryId, Name = "Test", Slug = "test" });

        for (int i = 0; i < 15; i++)
        {
            _dbContext.Products.Add(new Product { Id = Guid.NewGuid(), Title = $"Product {i}", Slug = $"product-{i}", CategoryId = categoryId });
        }
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Act: Get page 2, 10 items per page
        PagedResult<Product> result = await _productsRepository.GetAllAsync(pageNumber: 2, itemsPerPage: 10, CancellationToken.None);

        // Assert
        Assert.Equal(15, result.TotalCount);
        Assert.Equal(2, result.PageNumber);
        Assert.Equal(10, result.ItemsPerPage);
        Assert.Equal(2, result.TotalPages);
        Assert.Equal(5, result.Items.Count);
        Assert.Empty(_dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task UpdateAsyncReturnsNewCategoryAndAttributes()
    {
        // Arrange
        Category oldCategory = new() { Name = "Phones", Slug = "phones" };
        Category newCategory = new() { Name = "Laptops", Slug = "laptops" };
        VariantAttributeModel attribute = new() { Name = "Color", Value = "Red" };
        ProductVariant variant = new() { Sku = "sku-1", BasePrice = 10 };
        Product product = new() { Title = "Title", Slug = "slug", CategoryId = oldCategory.Id, Variants = [variant] };

        _dbContext.Categories.AddRange(oldCategory, newCategory);
        _dbContext.VariantAttributes.Add(attribute);
        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        Product tracked = (await _productsRepository.GetAsync(product.Id, CancellationToken.None))!;
        tracked.Update(new UpdateProductDto("Title", "slug", null, null, true, newCategory.Id, [],
            [new UpdateProductVariantDto(variant.Id, "sku-1", 10, null, [], [attribute.Id])]));

        // Act
        Product updated = await _productsRepository.UpdateAsync(tracked, tracked.Version, CancellationToken.None);

        // Assert
        Assert.Equal("Laptops", updated.Category?.Name);
        Assert.Equal("Red", updated.Variants.Single().VariantAttributes.Single().Attribute?.Value);
    }

    [Fact]
    public async Task AddAsyncSavesVariantMedia()
    {
        // Arrange
        Product product = await CreateProductWithMediaAsync();

        // Act
        ProductDto dto = (await _productsRepository.AddAsync(product, CancellationToken.None)).ToDto();

        // Assert
        Assert.Equal("product-photo", Assert.Single(dto.Media).Url);
        Assert.Equal("variant-photo", Assert.Single(dto.Variants.Single().Media).Url);

        List<ProductMedia> stored = await _dbContext.ProductMedia.AsNoTracking().ToListAsync(CancellationToken.None);
        Assert.Equal(2, stored.Count);
        Assert.All(stored, x => Assert.Equal(product.Id, x.ProductId));
    }

    [Fact]
    public async Task UpdateAsyncKeepsAndAddsVariantMedia()
    {
        // Arrange
        Product product = await _productsRepository.AddAsync(await CreateProductWithMediaAsync(), CancellationToken.None);
        ProductVariant variant = product.Variants.Single();
        ProductMedia productPhoto = product.Media.Single(x => x.ProductVariantId is null);
        ProductMedia variantPhoto = variant.Media.Single();
        _dbContext.ChangeTracker.Clear();

        UpdateProductMediaDto newPhoto = new(Guid.Empty, "new-photo", null, MediaType.Image, 2, false);
        UpdateProductDto dto = new("Title", "slug", null, null, true, product.CategoryId,
            [new UpdateProductMediaDto(productPhoto.Id, productPhoto.Url, null, MediaType.Image, 1, true)],
            [
                new UpdateProductVariantDto(variant.Id, "sku-1", 10, null, [new UpdateProductMediaDto(variantPhoto.Id, variantPhoto.Url, null, MediaType.Image, 1, true), newPhoto], []),
                new UpdateProductVariantDto(Guid.Empty, "sku-2", 20, null, [newPhoto], [])
            ]);

        Product tracked = (await _productsRepository.GetAsync(product.Id, CancellationToken.None))!;
        tracked.Update(dto);

        // Act
        await _productsRepository.UpdateAsync(tracked, tracked.Version, CancellationToken.None);

        // Assert
        _dbContext.ChangeTracker.Clear();
        ProductDto updated = (await _productsRepository.GetAsync(product.Id, CancellationToken.None))!.ToDto();

        Assert.Equal(productPhoto.Id, Assert.Single(updated.Media).Id);

        ProductVariantDto existingVariant = updated.Variants.Single(x => x.Sku == "sku-1");
        Assert.Equal(2, existingVariant.Media.Count);
        Assert.Contains(existingVariant.Media, x => x.Id == variantPhoto.Id);
        Assert.Single(updated.Variants.Single(x => x.Sku == "sku-2").Media);

        List<ProductMedia> stored = await _dbContext.ProductMedia.AsNoTracking().ToListAsync(CancellationToken.None);
        Assert.Equal(4, stored.Count);
        Assert.All(stored, x => Assert.Equal(product.Id, x.ProductId));
    }

    [Fact]
    public async Task MediaNeverMovesBetweenProductAndVariant()
    {
        // Arrange
        Product tracked = await AddAndReloadProductWithMediaAsync();
        AssertMedia(tracked, ["product-photo"], ["variant-photo"]);

        ProductVariant variant = tracked.Variants.Single();
        UpdateProductMediaDto variantPhoto = new(variant.Media.Single().Id, "variant-photo", null, MediaType.Image, 1, true);
        UpdateProductDto dto = CreateUpdateDto(tracked, [new UpdateProductVariantDto(variant.Id, "sku-1", 10, null, [variantPhoto], [])]);

        // Act & Assert: a new photo for the product
        dto.ProductMedia.Add(new UpdateProductMediaDto(Guid.Empty, "new-product-photo", null, MediaType.Image, 2, false));
        tracked = await UpdateAndReloadAsync(tracked, dto);
        AssertMedia(tracked, ["new-product-photo", "product-photo"], ["variant-photo"]);

        // Act & Assert: a new photo for the variant, while the product goes back to one photo
        dto = CreateUpdateDto(tracked, [new UpdateProductVariantDto(variant.Id, "sku-1", 10, null,
            [variantPhoto, new UpdateProductMediaDto(Guid.Empty, "new-variant-photo", null, MediaType.Image, 2, false)], [])]);
        tracked = await UpdateAndReloadAsync(tracked, dto);
        AssertMedia(tracked, ["product-photo"], ["new-variant-photo", "variant-photo"]);
    }

    [Fact]
    public async Task UpdateAsyncDeletesMediaRemovedFromVariant()
    {
        // Arrange
        Product tracked = await AddAndReloadProductWithMediaAsync();
        ProductVariant variant = tracked.Variants.Single();

        // The variant stays but its photo is left out
        tracked.Update(CreateUpdateDto(tracked, [new UpdateProductVariantDto(variant.Id, "sku-1", 10, null, [], [])]));

        // Act
        await _productsRepository.UpdateAsync(tracked, tracked.Version, CancellationToken.None);

        // Assert
        ProductMedia stored = Assert.Single(await _dbContext.ProductMedia.AsNoTracking().ToListAsync(CancellationToken.None));
        Assert.Equal("product-photo", stored.Url);
    }

    [Fact]
    public async Task UpdateAsyncDeletesMediaOfRemovedVariant()
    {
        // Arrange
        Product tracked = await AddAndReloadProductWithMediaAsync();
        tracked.Update(CreateUpdateDto(tracked, []));

        // Act
        await _productsRepository.UpdateAsync(tracked, tracked.Version, CancellationToken.None);

        // Assert
        Assert.Empty(await _dbContext.ProductVariants.AsNoTracking().ToListAsync(CancellationToken.None));

        ProductMedia stored = Assert.Single(await _dbContext.ProductMedia.AsNoTracking().ToListAsync(CancellationToken.None));
        Assert.Equal("product-photo", stored.Url);
    }

    private async Task<Product> AddAndReloadProductWithMediaAsync()
    {
        Product product = await _productsRepository.AddAsync(await CreateProductWithMediaAsync(), CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        return (await _productsRepository.GetAsync(product.Id, CancellationToken.None))!;
    }

    private async Task<Product> UpdateAndReloadAsync(Product product, UpdateProductDto dto)
    {
        product.Update(dto);
        await _productsRepository.UpdateAsync(product, product.Version, CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        return (await _productsRepository.GetAsync(product.Id, CancellationToken.None))!;
    }

    private static void AssertMedia(Product product, string[] productPhotos, string[] variantPhotos)
    {
        ProductDto dto = product.ToDto();

        Assert.Equal(productPhotos, dto.Media.Select(x => x.Url).Order());
        Assert.Equal(variantPhotos, dto.Variants.Single().Media.Select(x => x.Url).Order());
    }

    // Keeps the product's first photo
    private static UpdateProductDto CreateUpdateDto(Product product, List<UpdateProductVariantDto> variants)
    {
        ProductMedia photo = product.Media.Single(x => x.ProductVariantId is null && x.Url == "product-photo");

        return new UpdateProductDto("Title", "slug", null, null, true, product.CategoryId,
            [new UpdateProductMediaDto(photo.Id, photo.Url, null, MediaType.Image, 1, true)],
            variants);
    }

    private async Task<Product> CreateProductWithMediaAsync()
    {
        Category category = new() { Name = "Laptops", Slug = "laptops" };
        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        CreateProductDto dto = new("Title", "slug", null, null, true, category.Id,
            [new CreateProductMediaDto("product-photo", null, MediaType.Image, 1, true)],
            [new CreateProductVariantDto("sku-1", 10, null, [new CreateProductMediaDto("variant-photo", null, MediaType.Image, 1, true)], [])]);

        return dto.ToModel();
    }
}