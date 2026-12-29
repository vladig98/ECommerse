namespace ECommerce.Catalog.Test.RepositoryTests;

public class CategoryRepositoryTests : IDisposable
{
    private readonly MainDbContext _dbContext;
    private readonly Mock<ILogger> _loggerMock;
    private readonly CategoryRepository _categoryRepository;
    private bool isDisposed;
    private IntPtr nativeResource = Marshal.AllocHGlobal(100);

    public CategoryRepositoryTests()
    {
        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _dbContext = new MainDbContext(options);
        _loggerMock = new Mock<ILogger>();
        _loggerMock.Setup(x => x.ForContext<CategoryRepository>()).Returns(_loggerMock.Object);
        _categoryRepository = new CategoryRepository(_dbContext, _loggerMock.Object);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (isDisposed)
        {
            return;
        }

        if (disposing)
        {
            _dbContext.Dispose();
        }

        if (nativeResource != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(nativeResource);
            nativeResource = IntPtr.Zero;
        }

        isDisposed = true;
    }

    [Fact]
    public async Task TestAddAsync()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        Category category = new() { Id = id, Name = "Laptops", Slug = "laptops" };

        // Act
        Category created = await _categoryRepository.AddAsync(category, CancellationToken.None);

        // Assert
        Assert.NotNull(created);
        Assert.Equal(id, created.Id);
        Assert.Equal(1, _dbContext.Categories.Count());

        EntityEntry<Category> trackedEntity = _dbContext.ChangeTracker.Entries<Category>().Single();
        Assert.Equal(EntityState.Unchanged, trackedEntity.State);

        Assert.Equal(category.Name, created.Name);
        Assert.Equal(category.Slug, created.Slug);
        Assert.Equal(category.ParentCategoryId, created.ParentCategoryId);
    }

    [Fact]
    public async Task TestDeleteAsync()
    {
        // Arrange
        Guid version = Guid.NewGuid();
        Guid id = Guid.NewGuid();
        Category category = new() { Id = id, Name = "Laptops", Slug = "laptops", Version = version };

        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Act
        (Category? deleted, bool isInUse) = await _categoryRepository.DeleteAsync(id, version, CancellationToken.None);

        // Assert
        Assert.False(isInUse);
        Assert.NotNull(deleted);
        Assert.Equal(0, _dbContext.Categories.Count());

        Assert.Equal(category.Id, deleted.Id);
        Assert.Equal(category.Name, deleted.Name);
        Assert.Equal(category.Slug, deleted.Slug);
        Assert.Equal(category.ParentCategoryId, deleted.ParentCategoryId);
    }

    [Fact]
    public async Task TestUpdateAsync()
    {
        // Arrange
        Guid version = Guid.NewGuid();
        Guid id = Guid.NewGuid();
        Category category = new() { Id = id, Name = "Laptops", Slug = "laptops", Version = version };

        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Simulate fetching and mutating in the service
        Category trackedCategory = (await _categoryRepository.GetAsync(id, CancellationToken.None))!;
        trackedCategory.Name = "Notebooks";

        // Act
        await _categoryRepository.UpdateAsync(trackedCategory, version, CancellationToken.None);

        // Assert
        Category? dbRecord = await _dbContext.Categories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, CancellationToken.None);
        Assert.NotNull(dbRecord);
        Assert.Equal("Notebooks", dbRecord.Name);
    }

    [Fact]
    public async Task TestGetAllAsync()
    {
        // Arrange
        for (int i = 0; i < 5; i++)
        {
            _dbContext.Categories.Add(new Category { Id = Guid.NewGuid(), Name = $"Cat {i}", Slug = $"cat-{i}" });
        }
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Act
        PagedResult<Category> result = await _categoryRepository.GetAllAsync(1, 10, CancellationToken.None);

        // Assert
        Assert.Equal(5, result.TotalCount);
        Assert.Equal(5, result.Items.Count);
        Assert.Empty(_dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task TestGetAsyncReturnsCategoryWithRelations()
    {
        // Arrange
        Guid parentId = Guid.NewGuid();
        Guid childId = Guid.NewGuid();

        Category parent = new() { Id = parentId, Name = "Electronics", Slug = "electronics" };
        Category child = new() { Id = childId, Name = "Laptops", Slug = "laptops", ParentCategoryId = parentId };

        _dbContext.Categories.Add(parent);
        _dbContext.Categories.Add(child);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        // Clear the tracker to ensure we are actually querying the DB and testing how the relations are loaded
        _dbContext.ChangeTracker.Clear();

        // Act
        Category? result = await _categoryRepository.GetAsync(childId, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(childId, result.Id);
        Assert.Equal("Laptops", result.Name);

        // Verify that the parent was linked
        Assert.NotNull(result.ParentCategory);
        Assert.Equal(parentId, result.ParentCategory.Id);
        Assert.Equal("Electronics", result.ParentCategory.Name);
    }

    [Fact]
    public async Task TestGetAsyncReturnsNullIfNotFound()
    {
        // Arrange
        Guid nonExistentId = Guid.NewGuid();

        // Act
        Category? result = await _categoryRepository.GetAsync(nonExistentId, CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task UpdateAsyncReturnsNewParent()
    {
        // Arrange
        (Category root, Category child, _) = await SeedTreeAsync();
        Category other = new() { Name = "Phones", Slug = "phones" };
        _dbContext.Categories.Add(other);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        Category tracked = (await _categoryRepository.GetAsync(child.Id, CancellationToken.None))!;
        tracked.Update(new UpdateCategoryDto("Laptops", "laptops", other.Id));

        // Act
        Category updated = await _categoryRepository.UpdateAsync(tracked, tracked.Version, CancellationToken.None);

        // Assert
        Assert.NotEqual(root.Id, updated.ParentCategoryId);
        Assert.Equal(other.Id, updated.ParentCategory?.Id);
        Assert.Single(updated.SubCategories);
    }

    [Fact]
    public async Task UpdateAsyncKeepsUnchangedParent()
    {
        // Arrange
        (Category root, Category child, _) = await SeedTreeAsync();

        Category tracked = (await _categoryRepository.GetAsync(child.Id, CancellationToken.None))!;
        tracked.Update(new UpdateCategoryDto("Notebooks", "notebooks", root.Id));

        // Act
        Category updated = await _categoryRepository.UpdateAsync(tracked, tracked.Version, CancellationToken.None);

        // Assert
        Assert.Equal(root.Id, updated.ParentCategory?.Id);

        Category stored = await _dbContext.Categories.AsNoTracking().FirstAsync(x => x.Id == child.Id, CancellationToken.None);
        Assert.Equal("Notebooks", stored.Name);
        Assert.Equal(root.Id, stored.ParentCategoryId);
    }

    [Fact]
    public async Task DeleteAsyncReturnsParent()
    {
        // Arrange
        (_, Category child, Category grandchild) = await SeedTreeAsync();

        // Act
        (Category? deleted, _) = await _categoryRepository.DeleteAsync(grandchild.Id, grandchild.Version, CancellationToken.None);

        // Assert
        Assert.Equal(child.Id, deleted?.ParentCategory?.Id);
    }

    [Fact]
    public async Task DeleteAsyncKeepsCategoryWithSubcategories()
    {
        // Arrange
        (_, Category child, Category grandchild) = await SeedTreeAsync();

        // Act
        (Category? deleted, bool isInUse) = await _categoryRepository.DeleteAsync(child.Id, child.Version, CancellationToken.None);

        // Assert
        Assert.True(isInUse);
        Assert.Null(deleted);

        Category stored = await _dbContext.Categories.AsNoTracking().SingleAsync(x => x.Id == grandchild.Id, CancellationToken.None);
        Assert.Equal(3, await _dbContext.Categories.CountAsync(CancellationToken.None));
        Assert.Equal(child.Id, stored.ParentCategoryId);
    }

    [Fact]
    public async Task DeleteAsyncKeepsCategoryWithProducts()
    {
        // Arrange
        (_, _, Category grandchild) = await SeedTreeAsync();

        _dbContext.Products.Add(new Product { Title = "Laptop", Slug = "laptop", CategoryId = grandchild.Id });
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Act
        (Category? deleted, bool isInUse) = await _categoryRepository.DeleteAsync(grandchild.Id, grandchild.Version, CancellationToken.None);

        // Assert
        Assert.True(isInUse);
        Assert.Null(deleted);
        Assert.True(await _dbContext.Categories.AnyAsync(x => x.Id == grandchild.Id, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsyncReturnsNotInUseWhenEntityMissing()
    {
        // Act
        (Category? deleted, bool isInUse) = await _categoryRepository.DeleteAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.False(isInUse);
        Assert.Null(deleted);
    }

    [Fact]
    public async Task WouldCreateCycleAsyncRejectsItselfAndAllDescendants()
    {
        // Arrange
        (Category root, Category child, Category grandchild) = await SeedTreeAsync();

        // Act & Assert
        Assert.True(await _categoryRepository.WouldCreateCycleAsync(root.Id, root.Id, CancellationToken.None));
        Assert.True(await _categoryRepository.WouldCreateCycleAsync(root.Id, child.Id, CancellationToken.None));
        Assert.True(await _categoryRepository.WouldCreateCycleAsync(root.Id, grandchild.Id, CancellationToken.None));
    }

    [Fact]
    public async Task WouldCreateCycleAsyncAllowsValidParents()
    {
        // Arrange
        (Category root, Category child, Category grandchild) = await SeedTreeAsync();

        // Act & Assert
        Assert.False(await _categoryRepository.WouldCreateCycleAsync(root.Id, null, CancellationToken.None));
        Assert.False(await _categoryRepository.WouldCreateCycleAsync(child.Id, root.Id, CancellationToken.None));
        Assert.False(await _categoryRepository.WouldCreateCycleAsync(grandchild.Id, root.Id, CancellationToken.None));
    }

    [Fact]
    public async Task WouldCreateCycleAsyncStopsWhenStoredDataAlreadyHasCycle()
    {
        // Arrange
        (Category root, _, Category grandchild) = await SeedTreeAsync();
        Category tracked = await _dbContext.Categories.FirstAsync(x => x.Id == root.Id, CancellationToken.None);
        tracked.ParentCategoryId = grandchild.Id;
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        // Act
        bool result = await _categoryRepository.WouldCreateCycleAsync(Guid.NewGuid(), grandchild.Id, CancellationToken.None);

        // Assert
        Assert.True(result);
    }

    // Electronics -> Laptops -> Gaming Laptops
    private async Task<(Category Root, Category Child, Category Grandchild)> SeedTreeAsync()
    {
        Category root = new() { Name = "Electronics", Slug = "electronics" };
        Category child = new() { Name = "Laptops", Slug = "laptops", ParentCategoryId = root.Id };
        Category grandchild = new() { Name = "Gaming Laptops", Slug = "gaming-laptops", ParentCategoryId = child.Id };

        _dbContext.Categories.AddRange(root, child, grandchild);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        return (root, child, grandchild);
    }

    [Fact]
    public async Task GetAsyncLoadsEveryLevelInBothDirections()
    {
        // Arrange
        (Category root, _, Category grandchild) = await SeedTreeAsync();

        // Act
        CategoryDto? rootDto = (await _categoryRepository.GetAsync(root.Id, CancellationToken.None)).ToDto();
        CategoryDto? grandchildDto = (await _categoryRepository.GetAsync(grandchild.Id, CancellationToken.None)).ToDto();

        // Assert
        Assert.Equal("Gaming Laptops", rootDto?.SubCategories.Single().SubCategories.Single().Name);
        Assert.Equal("Electronics", grandchildDto?.ParentCategory?.ParentCategory?.Name);
    }

    [Fact]
    public async Task GetAllAsyncLoadsRelativesFromOtherPages()
    {
        // Arrange
        (Category root, Category child, Category grandchild) = await SeedTreeAsync();

        // Act: one category per page, so its relatives are never on the same page
        List<Category> categories = [];
        for (int page = 1; page <= 3; page++)
        {
            PagedResult<Category> result = await _categoryRepository.GetAllAsync(page, 1, CancellationToken.None);
            Assert.Equal(3, result.TotalCount);
            Assert.Equal(3, result.TotalPages);
            categories.Add(Assert.Single(result.Items));
        }

        // Assert
        Dictionary<Guid, Category> byId = categories.ToDictionary(x => x.Id);
        Assert.Equal(grandchild.Id, byId[root.Id].SubCategories.Single().SubCategories.Single().Id);
        Assert.Equal(root.Id, byId[child.Id].ParentCategory?.Id);
        Assert.Equal(root.Id, byId[grandchild.Id].ParentCategory?.ParentCategory?.Id);
    }
}