namespace ECommerce.Catalog.Test.ServicesTests;

// The other service tests decide themselves what the database answers.
// These run on a real one, to be sure that it answers with the codes that the services look for
[Collection<PostgresCollection>]
public sealed class ConstraintErrorTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Username = "testuser";

    private readonly Category _category = new() { Name = "Laptops", Slug = "laptops" };
    private readonly VariantAttributeModel _red = new() { Name = "Color", Value = "Red" };

    private CreateProductDto _laptop = null!;
    private MainDbContext _dbContext = null!;

    public async ValueTask InitializeAsync()
    {
        _laptop = new("Laptop", "laptop", null, null, true, _category.Id, [], [new("SKU-1", 10, "12345678", [], [_red.Id])]);
        _dbContext = await postgres.CreateEmptyDatabaseAsync();
        _dbContext.AddRange(_category, _red);
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        ApiResponse<ProductDto> response = await CreateAsync(_laptop);
        Assert.Null(response.Error);
        _dbContext.ChangeTracker.Clear();
    }

    public ValueTask DisposeAsync() => _dbContext.DisposeAsync();

    [Theory]
    [InlineData("slug", ErrorCodes.Conflict)]
    [InlineData("sku", ErrorCodes.Conflict)]
    [InlineData("gtin", ErrorCodes.Conflict)]
    [InlineData("category", ErrorCodes.BadRequest)]
    [InlineData("attribute", ErrorCodes.BadRequest)]
    public async Task ProductWithInvalidValueIsRejected(string problem, ErrorCodes code)
    {
        CreateProductVariantDto variant = new("SKU-2", 10, "87654321", [], []);
        CreateProductDto phone = _laptop with { Title = "Phone", Slug = "phone", ProductVariants = [variant] };

        ApiResponse<ProductDto> response = await CreateAsync(problem switch
        {
            "slug" => phone with { Slug = "laptop" },
            "sku" => phone with { ProductVariants = [variant with { Sku = "SKU-1" }] },
            "gtin" => phone with { ProductVariants = [variant with { Gtin = "12345678" }] },
            "category" => phone with { CategoryId = Guid.NewGuid() },
            "attribute" => phone with { ProductVariants = [variant with { Attributes = [Guid.NewGuid()] }] },
            _ => throw new ArgumentOutOfRangeException(nameof(problem))
        });

        Assert.Equal(code, response.Code);
    }

    [Theory]
    [InlineData("slug", ErrorCodes.Conflict)]
    [InlineData("parent", ErrorCodes.BadRequest)]
    public async Task CategoryWithInvalidValueIsRejected(string problem, ErrorCodes code)
    {
        CreateCategoryDto phones = problem == "slug" ? new("Phones", "laptops") : new("Phones", "phones", Guid.NewGuid());
        CategoryService service = new(new CategoryRepository(_dbContext, NullLogger<CategoryRepository>.Instance), NullLogger<CategoryService>.Instance);

        Assert.Equal(code, (await service.CreateAsync(Username, phones, CancellationToken.None)).Code);
    }

    [Fact]
    public async Task DuplicateAttributeIsRejected()
    {
        ApiResponse<VariantAttributeDto> response =
            await CreateAttributeService().CreateAsync(Username, new CreateVariantAttributeDto("Color", "Red"), CancellationToken.None);

        Assert.Equal(ErrorCodes.Conflict, response.Code);
    }

    [Fact]
    public async Task AttributeInUseIsNotDeleted()
    {
        ApiResponse<VariantAttributeDto> response =
            await CreateAttributeService().DeleteAsync(Username, _red.Id, _red.Version, CancellationToken.None);

        Assert.Equal(ErrorCodes.Conflict, response.Code);
    }

    private Task<ApiResponse<ProductDto>> CreateAsync(CreateProductDto dto) =>
        new ProductService(new ProductsRepository(_dbContext, NullLogger<ProductsRepository>.Instance), NullLogger<ProductService>.Instance)
            .CreateAsync(Username, dto, CancellationToken.None);

    private VariantAttributeService CreateAttributeService() =>
        new(new VariantAttributeRepository(_dbContext, NullLogger<VariantAttributeRepository>.Instance), NullLogger<VariantAttributeService>.Instance);
}