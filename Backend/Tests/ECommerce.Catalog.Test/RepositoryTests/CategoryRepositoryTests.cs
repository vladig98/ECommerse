namespace ECommerce.Catalog.Test.RepositoryTests;

[Collection<PostgresCollection>]
public sealed class CategoryRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    // Each category is the parent of the next one
    private static readonly string[] Tree = ["Electronics", "Computers", "Laptops", "Gaming", "Accessories"];

    private readonly List<Category> _tree = [];

    private MainDbContext _dbContext = null!;
    private CategoryRepository _categoryRepository = null!;

    // Every test starts with only the tree
    public async ValueTask InitializeAsync()
    {
        Mock<ILogger> logger = new();
        logger.Setup(x => x.ForContext<CategoryRepository>()).Returns(logger.Object);

        _dbContext = await postgres.CreateEmptyDatabaseAsync();
        _categoryRepository = new CategoryRepository(_dbContext, logger.Object);

        foreach (string name in Tree)
        {
            Category category = new() { Name = name, Slug = name.ToLowerInvariant(), ParentCategoryId = _tree.LastOrDefault()?.Id };
            _tree.Add(category);

            // Saved one by one, so that each category is newer than its parent
            _dbContext.Categories.Add(category);
            await _dbContext.SaveChangesAsync(CancellationToken.None);
        }

        _dbContext.ChangeTracker.Clear();
    }

    public ValueTask DisposeAsync() => _dbContext.DisposeAsync();

    // --- AddAsync ---

    [Fact]
    public async Task AddAsyncSavesCategory()
    {
        Category category = new() { Name = "Phones", Slug = "phones", ParentCategoryId = _tree[0].Id };

        Category created = await _categoryRepository.AddAsync(category, CancellationToken.None);

        Assert.Equal("Electronics", created.ParentCategory?.Name);

        Category stored = await GetStoredAsync(category.Id);
        Assert.Equal("Phones", stored.Name);
        Assert.Equal("phones", stored.Slug);
        Assert.Equal(_tree[0].Id, stored.ParentCategoryId);
    }

    [Fact]
    public async Task AddAsyncFailsWhenSlugExists()
    {
        Category duplicate = new() { Name = "Other laptops", Slug = "laptops" };

        await PostgresFixture.AssertRejectedAsync("IX_Categories_Slug", () => _categoryRepository.AddAsync(duplicate, CancellationToken.None));

        Assert.Equal(Tree, await GetStoredNamesAsync());
    }

    // --- GetAsync and GetAllAsync ---

    [Fact]
    public async Task GetAsyncReturnsCategoryWithAllRelatives()
    {
        Category? category = await _categoryRepository.GetAsync(_tree[2].Id, CancellationToken.None);

        Assert.Equal("Laptops", category?.Name);
        AssertRelatives(category!, ["Computers", "Electronics"], ["Gaming", "Accessories"]);
    }

    [Fact]
    public async Task GetAllAsyncReturnsPageWithAllRelatives()
    {
        PagedResult<Category> page = await _categoryRepository.GetAllAsync(2, 2, CancellationToken.None);

        // Newest first. Most of the relatives are on other pages
        Assert.Equal(["Laptops", "Computers"], page.Items.Select(x => x.Name));
        Assert.Equal((5, 3), (page.TotalCount, page.TotalPages));
        AssertRelatives(page.Items[0], ["Computers", "Electronics"], ["Gaming", "Accessories"]);
        AssertRelatives(page.Items[1], ["Electronics"], ["Laptops", "Gaming", "Accessories"]);
    }

    // --- UpdateAsync ---

    [Fact]
    public async Task UpdateAsyncSavesChangesAndReturnsAllRelatives()
    {
        Category category = await LoadWithoutRelativesAsync(_tree[3].Id);

        // Moves Gaming, together with Accessories, from Laptops to Computers
        category.Update(new UpdateCategoryDto("Games", "games", _tree[1].Id));
        Category updated = await _categoryRepository.UpdateAsync(category, category.Version, CancellationToken.None);

        AssertRelatives(updated, ["Computers", "Electronics"], ["Accessories"]);

        Category stored = await GetStoredAsync(category.Id);
        Assert.Equal("Games", stored.Name);
        Assert.Equal("games", stored.Slug);
        Assert.Equal(_tree[1].Id, stored.ParentCategoryId);
    }

    [Fact]
    public async Task UpdateAsyncFailsWhenSlugExists()
    {
        Category category = await LoadWithoutRelativesAsync(_tree[3].Id);
        category.Slug = "laptops";

        await PostgresFixture.AssertRejectedAsync("IX_Categories_Slug", () => _categoryRepository.UpdateAsync(category, category.Version, CancellationToken.None));

        Assert.Equal("gaming", (await GetStoredAsync(category.Id)).Slug);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsyncFailsWhenVersionIsMissingOrOutdated(bool isMissing)
    {
        Guid version = isMissing ? Guid.Empty : _tree[3].Version;
        await ChangeAsSomeoneElseAsync(_tree[3].Id);

        Category category = await LoadWithoutRelativesAsync(_tree[3].Id);
        category.Name = "My change";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            _categoryRepository.UpdateAsync(category, version, CancellationToken.None));

        Assert.Equal("Their change", (await GetStoredAsync(category.Id)).Name);
    }

    // --- DeleteAsync ---

    [Fact]
    public async Task DeleteAsyncRemovesOnlyTheCategoryAndReturnsAllParents()
    {
        (Category? deleted, bool isInUse) = await _categoryRepository.DeleteAsync(_tree[4].Id, _tree[4].Version, CancellationToken.None);

        Assert.False(isInUse);
        Assert.Equal("Accessories", deleted?.Name);
        AssertRelatives(deleted!, ["Gaming", "Laptops", "Computers", "Electronics"], []);
        Assert.Equal(Tree[..4], await GetStoredNamesAsync());
    }

    [Theory]
    [InlineData(0)] // Only has subcategories
    [InlineData(2)] // Has two levels of parents and two levels of subcategories
    [InlineData(3)] // Has three levels of parents and one subcategory
    public async Task DeleteAsyncKeepsCategoryWithSubcategories(int level)
    {
        (Category? deleted, bool isInUse) = await _categoryRepository.DeleteAsync(_tree[level].Id, _tree[level].Version, CancellationToken.None);

        Assert.True(isInUse);
        Assert.Null(deleted);
        Assert.Equal(Tree, await GetStoredNamesAsync());
    }

    [Fact]
    public async Task DeleteAsyncKeepsCategoryWithProducts()
    {
        _dbContext.Products.Add(new Product { Title = "Mouse", Slug = "mouse", CategoryId = _tree[4].Id });
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();

        (Category? deleted, bool isInUse) = await _categoryRepository.DeleteAsync(_tree[4].Id, _tree[4].Version, CancellationToken.None);

        Assert.True(isInUse);
        Assert.Null(deleted);
        Assert.Equal(Tree, await GetStoredNamesAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsyncFailsWhenVersionIsMissingOrOutdated(bool isMissing)
    {
        Guid version = isMissing ? Guid.Empty : _tree[4].Version;
        await ChangeAsSomeoneElseAsync(_tree[4].Id);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            _categoryRepository.DeleteAsync(_tree[4].Id, version, CancellationToken.None));

        Assert.Equal("Their change", (await GetStoredAsync(_tree[4].Id)).Name);
    }

    // --- WouldCreateCycleAsync ---

    [Fact]
    public async Task WouldCreateCycleAsyncAllowsValidParent()
    {
        Assert.False(await _categoryRepository.WouldCreateCycleAsync(_tree[4].Id, _tree[0].Id, CancellationToken.None));
        Assert.False(await _categoryRepository.WouldCreateCycleAsync(_tree[4].Id, null, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)] // Itself
    [InlineData(1)] // Its own subcategory
    [InlineData(4)] // Four levels below it
    public async Task WouldCreateCycleAsyncRejectsItselfAndEverythingBelow(int newParentLevel)
    {
        Assert.True(await _categoryRepository.WouldCreateCycleAsync(_tree[0].Id, _tree[newParentLevel].Id, CancellationToken.None));
    }

    [Fact]
    public async Task WouldCreateCycleAsyncStopsWhenStoredDataAlreadyHasCycle()
    {
        Category top = await LoadWithoutRelativesAsync(_tree[0].Id);
        top.ParentCategoryId = _tree[4].Id;
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        Assert.True(await _categoryRepository.WouldCreateCycleAsync(Guid.NewGuid(), _tree[4].Id, CancellationToken.None));
    }

    // --- Missing category ---

    [Fact]
    public async Task MissingCategoryIsNotFound()
    {
        Assert.Null(await _categoryRepository.GetAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Equal((null, false), await _categoryRepository.DeleteAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));
    }

    // --- Helpers ---

    // Every save gives a category a new version, so the one we read before is now outdated
    private Task<int> ChangeAsSomeoneElseAsync(Guid id) =>
        _dbContext.Categories.Where(x => x.Id == id).ExecuteUpdateAsync(
            x => x.SetProperty(c => c.Name, "Their change").SetProperty(c => c.Version, Guid.NewGuid()),
            CancellationToken.None);

    // Leaves the relatives for the repository to load
    private Task<Category> LoadWithoutRelativesAsync(Guid id) =>
        _dbContext.Categories.SingleAsync(x => x.Id == id, CancellationToken.None);

    private Task<Category> GetStoredAsync(Guid id) =>
        _dbContext.Categories.AsNoTracking().SingleAsync(x => x.Id == id, CancellationToken.None);

    private Task<List<string>> GetStoredNamesAsync() =>
        _dbContext.Categories.OrderBy(x => x.CreatedAt).Select(x => x.Name).ToListAsync(CancellationToken.None);

    // Follows the links in both directions. A loop fails the test instead of running forever
    private static void AssertRelatives(Category category, string[] parents, string[] subcategories)
    {
        Assert.Equal(parents, Walk(category, x => x.ParentCategory));
        Assert.Equal(subcategories, Walk(category, x => x.SubCategories.SingleOrDefault()));
    }

    private static List<string> Walk(Category category, Func<Category, Category?> next)
    {
        HashSet<Category> visited = [category];
        List<string> names = [];

        for (Category? current = next(category); current is not null; current = next(current))
        {
            Assert.True(visited.Add(current), $"'{current.Name}' leads back to itself.");
            names.Add(current.Name);
        }

        return names;
    }
}