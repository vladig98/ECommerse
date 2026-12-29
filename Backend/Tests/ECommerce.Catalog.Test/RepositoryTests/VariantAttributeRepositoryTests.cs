namespace ECommerce.Catalog.Test.RepositoryTests;

[Collection<PostgresCollection>]
public sealed class VariantAttributeRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string UniqueNameAndValue = "IX_VariantAttributes_Name_Value";

    private readonly VariantAttributeModel _red = new() { Name = "Color", Value = "Red" };
    private readonly VariantAttributeModel _blue = new() { Name = "Color", Value = "Blue" };

    private MainDbContext _dbContext = null!;
    private VariantAttributeRepository _repository = null!;

    public async ValueTask InitializeAsync()
    {
        Mock<ILogger> logger = new();
        logger.Setup(x => x.ForContext<VariantAttributeRepository>()).Returns(logger.Object);

        _dbContext = await postgres.CreateEmptyDatabaseAsync();
        _repository = new VariantAttributeRepository(_dbContext, logger.Object);

        // Saved one by one, so that Blue is the newest
        await SaveAsync(_red);
        await SaveAsync(_blue);
    }

    public ValueTask DisposeAsync() => _dbContext.DisposeAsync();

    // --- One happy flow per method ---

    [Fact]
    public async Task AddAsyncSavesAttribute()
    {
        // The same value is fine under another name
        await _repository.AddAsync(new VariantAttributeModel { Name = "Cable color", Value = "Red" }, CancellationToken.None);

        Assert.Equal(["Cable color: Red", "Color: Blue", "Color: Red"], await GetStoredAsync());
    }

    [Fact]
    public async Task GetAsyncReturnsAttribute()
    {
        VariantAttributeModel? attribute = await _repository.GetAsync(_red.Id, CancellationToken.None);

        Assert.Equal(("Color", "Red"), (attribute?.Name, attribute?.Value));
    }

    [Fact]
    public async Task GetAllAsyncReturnsPage()
    {
        PagedResult<VariantAttributeModel> page = await _repository.GetAllAsync(2, 1, CancellationToken.None);

        // Newest first
        Assert.Equal("Red", Assert.Single(page.Items).Value);
        Assert.Equal((2, 2), (page.TotalCount, page.TotalPages));
    }

    [Fact]
    public async Task UpdateAsyncSavesChanges()
    {
        VariantAttributeModel attribute = (await _repository.GetAsync(_red.Id, CancellationToken.None))!;
        attribute.Value = "Green";

        await _repository.UpdateAsync(attribute, _red.Version, CancellationToken.None);

        Assert.Equal(["Color: Blue", "Color: Green"], await GetStoredAsync());
    }

    [Fact]
    public async Task DeleteAsyncRemovesAttribute()
    {
        VariantAttributeModel? deleted = await _repository.DeleteAsync(_red.Id, _red.Version, CancellationToken.None);

        Assert.Equal("Red", deleted?.Value);
        Assert.Equal(["Color: Blue"], await GetStoredAsync());
    }

    // --- Name and value ---

    [Theory]
    [InlineData("Color")]
    [InlineData("COLOR")] // Names ignore upper and lower case
    public async Task AddAsyncFailsWhenNameAndValueExist(string name)
    {
        await PostgresFixture.AssertRejectedAsync(UniqueNameAndValue, () =>
            _repository.AddAsync(new VariantAttributeModel { Name = name, Value = "Red" }, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateAsyncFailsWhenNameAndValueExist()
    {
        VariantAttributeModel attribute = (await _repository.GetAsync(_blue.Id, CancellationToken.None))!;
        attribute.Value = "Red";

        await PostgresFixture.AssertRejectedAsync(UniqueNameAndValue, () =>
            _repository.UpdateAsync(attribute, _blue.Version, CancellationToken.None));
    }

    [Theory]
    [InlineData("Color")]
    [InlineData("COLOR")]
    public async Task UpdateAsyncAcceptsItsOwnNameAndValue(string name)
    {
        VariantAttributeModel attribute = (await _repository.GetAsync(_red.Id, CancellationToken.None))!;
        attribute.Update(new UpdateVariantAttributeDto(name, "Red"));

        await _repository.UpdateAsync(attribute, _red.Version, CancellationToken.None);

        Assert.Contains($"{name}: Red", await GetStoredAsync());
    }

    // --- Version ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsyncFailsWhenVersionIsMissingOrOutdated(bool isMissing)
    {
        await ChangeAsSomeoneElseAsync();
        VariantAttributeModel attribute = (await _repository.GetAsync(_red.Id, CancellationToken.None))!;
        attribute.Value = "My change";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            _repository.UpdateAsync(attribute, isMissing ? Guid.Empty : _red.Version, CancellationToken.None));

        Assert.Equal(["Color: Blue", "Color: Their change"], await GetStoredAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsyncFailsWhenVersionIsMissingOrOutdated(bool isMissing)
    {
        await ChangeAsSomeoneElseAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            _repository.DeleteAsync(_red.Id, isMissing ? Guid.Empty : _red.Version, CancellationToken.None));

        Assert.Equal(["Color: Blue", "Color: Their change"], await GetStoredAsync());
    }

    // --- In use or missing ---

    [Fact]
    public async Task DeleteAsyncFailsWhenVariantUsesAttribute()
    {
        Category category = new() { Name = "Laptops", Slug = "laptops" };
        ProductVariant variant = new() { Sku = "SKU-1", BasePrice = 1, VariantAttributes = [new() { AttributeId = _red.Id }] };
        await SaveAsync(category);
        await SaveAsync(new Product { Title = "Laptop", Slug = "laptop", CategoryId = category.Id, Variants = [variant] });

        await PostgresFixture.AssertRejectedAsync("FK_ProductVariantAttributes_VariantAttributes_AttributeId", () =>
            _repository.DeleteAsync(_red.Id, _red.Version, CancellationToken.None));

        Assert.Equal(["Color: Blue", "Color: Red"], await GetStoredAsync());
    }

    [Fact]
    public async Task MissingAttributeIsNotFound()
    {
        Assert.Null(await _repository.GetAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await _repository.DeleteAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));
    }

    // --- Helpers ---

    private async Task SaveAsync(BaseModel entity)
    {
        _dbContext.Add(entity);
        await _dbContext.SaveChangesAsync(CancellationToken.None);
        _dbContext.ChangeTracker.Clear();
    }

    private async Task ChangeAsSomeoneElseAsync()
    {
        await using MainDbContext dbContext = postgres.CreateContext();
        VariantAttributeModel attribute = await dbContext.VariantAttributes.SingleAsync(x => x.Id == _red.Id, CancellationToken.None);
        attribute.Value = "Their change";
        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<List<string>> GetStoredAsync()
    {
        List<VariantAttributeModel> attributes = await _dbContext.VariantAttributes.AsNoTracking().ToListAsync(CancellationToken.None);

        return [.. attributes.Select(x => $"{x.Name}: {x.Value}").Order(StringComparer.Ordinal)];
    }
}