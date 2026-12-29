namespace ECommerce.Catalog.Test.ServicesTests;

// A cached product contains its category, photos, variants and attributes, and a cached category contains its relatives.
// Each test caches everything, changes one entity, and then compares everything in the cache with the database
[Collection<PostgresCollection>]
public sealed class CachedRelatedEntitiesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Username = "testuser";

    // Electronics > Laptops > Gaming
    private readonly Category _electronics = new() { Name = "Electronics", Slug = "electronics" };
    private readonly Category _laptops = new() { Name = "Laptops", Slug = "laptops" };
    private readonly Category _gaming = new() { Name = "Gaming", Slug = "gaming" };
    private readonly VariantAttributeModel _red = new() { Name = "Color", Value = "Red" };
    private readonly VariantAttributeModel _blue = new() { Name = "Color", Value = "Blue" };

    private readonly FakeRedis _redis = new();
    private readonly List<MainDbContext> _dbContexts = [];

    // In Laptops. Has a photo, and a variant with a photo and an attribute
    private Product _laptop = null!;

    // In Electronics, so it contains Laptops as a subcategory
    private Product _charger = null!;

    private HybridCache _cache = null!;

    public async ValueTask InitializeAsync()
    {
        _laptops.ParentCategoryId = _electronics.Id;
        _gaming.ParentCategoryId = _laptops.Id;
        _laptop = CreateProduct("laptop", _laptops, [Photo("laptop")], [new("SKU-1", 10, null, [Photo("variant")], [_red.Id])]);
        _charger = CreateProduct("charger", _electronics, [], []);

        MainDbContext dbContext = await postgres.CreateEmptyDatabaseAsync();
        _dbContexts.Add(dbContext);
        dbContext.AddRange(_electronics, _laptops, _gaming, _red, _blue, _laptop, _charger);
        await dbContext.SaveChangesAsync(CancellationToken.None);

        StartApp();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (MainDbContext dbContext in _dbContexts)
        {
            await dbContext.DisposeAsync();
        }
    }

    public static TheoryData<string, string> Changes()
    {
        string[] changes =
        [
            "rename category", "rename parent category", "rename subcategory",
            "add subcategory", "delete subcategory", "move subcategory",
            "rename attribute", "swap attribute",
            "change photo", "remove photo",
            "change variant", "remove variant",
            "change variant photo", "remove variant photo",
            "move product"
        ];

        // Restarting empties the memory of the app, so everything comes from Redis
        string[] states = ["running", "restarted", "redis is down"];

        TheoryData<string, string> data = [];
        foreach (string change in changes)
        {
            foreach (string state in states)
            {
                data.Add(change, state);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task CacheMatchesDatabaseAfterChange(string change, string state)
    {
        List<string> before = await ReadEverythingAsync(isCached: true);
        await WaitForRedisAsync();
        _redis.IsDown = state == "redis is down";

        await ChangeAsync(change, CreateServices(isCached: true));

        if (state == "restarted")
        {
            StartApp();
        }

        List<string> cached = await ReadEverythingAsync(isCached: true);
        List<string> stored = await ReadEverythingAsync(isCached: false);

        Assert.NotEqual(before, stored);
        Assert.Equal(stored, cached);
    }

    // --- Changes ---

    private async Task ChangeAsync(string change, Services services)
    {
        UpdateProductDto product = ToUpdate(_laptop);
        UpdateProductMediaDto photo = product.ProductMedia.Single();
        UpdateProductVariantDto variant = product.ProductVariants.Single();
        UpdateProductMediaDto variantPhoto = variant.Media.Single();

        string? error = change switch
        {
            "rename category" => await UpdateCategoryAsync(_laptops, "New name", _electronics),
            "rename parent category" => await UpdateCategoryAsync(_electronics, "New name", null),
            "rename subcategory" => await UpdateCategoryAsync(_gaming, "New name", _laptops),
            "move subcategory" => await UpdateCategoryAsync(_gaming, "Gaming", _electronics),
            "add subcategory" => (await services.Categories.CreateAsync(
                Username, new CreateCategoryDto("Office", "office", _laptops.Id), CancellationToken.None)).Error,
            "delete subcategory" => (await services.Categories.DeleteAsync(
                Username, _gaming.Id, _gaming.Version, CancellationToken.None)).Error,
            "rename attribute" => (await services.Attributes.UpdateAsync(
                Username, _red.Id, _red.Version, new UpdateVariantAttributeDto("Color", "Dark red"), CancellationToken.None)).Error,
            "swap attribute" => await UpdateVariantAsync(variant with { Attributes = [_blue.Id] }),
            "change photo" => await UpdateProductAsync(product with { ProductMedia = [photo with { Url = Url("new") }] }),
            "remove photo" => await UpdateProductAsync(product with { ProductMedia = [] }),
            "change variant" => await UpdateVariantAsync(variant with { BasePrice = 20 }),
            "remove variant" => await UpdateProductAsync(product with { ProductVariants = [] }),
            "change variant photo" => await UpdateVariantAsync(variant with { Media = [variantPhoto with { Url = Url("new") }] }),
            "remove variant photo" => await UpdateVariantAsync(variant with { Media = [] }),
            "move product" => await UpdateProductAsync(product with { CategoryId = _electronics.Id }),
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };

        Assert.Null(error);

        async Task<string?> UpdateCategoryAsync(Category category, string name, Category? parent) =>
            (await services.Categories.UpdateAsync(
                Username, category.Id, category.Version, new UpdateCategoryDto(name, category.Slug, parent?.Id), CancellationToken.None)).Error;

        async Task<string?> UpdateProductAsync(UpdateProductDto dto) =>
            (await services.Products.UpdateAsync(Username, _laptop.Id, _laptop.Version, dto, CancellationToken.None)).Error;

        Task<string?> UpdateVariantAsync(UpdateProductVariantDto dto) => UpdateProductAsync(product with { ProductVariants = [dto] });
    }

    // --- Reading ---

    private async Task<List<string>> ReadEverythingAsync(bool isCached)
    {
        List<string> values = [];

        // Each read is a request of its own
        Services Request() => CreateServices(isCached);

        foreach (Product product in new[] { _laptop, _charger })
        {
            values.Add(Describe(await Request().Products.GetAsync(Username, product.Id, CancellationToken.None)));
        }

        foreach (Category category in new[] { _electronics, _laptops, _gaming })
        {
            values.Add(Describe(await Request().Categories.GetAsync(Username, category.Id, CancellationToken.None)));
        }

        values.Add(Describe(await Request().Attributes.GetAsync(Username, _red.Id, CancellationToken.None)));
        values.Add(Describe(await Request().Products.GetAllAsync(Username, 1, 10, CancellationToken.None)));
        values.Add(Describe(await Request().Categories.GetAllAsync(Username, 1, 10, CancellationToken.None)));
        values.Add(Describe(await Request().Attributes.GetAllAsync(Username, 1, 10, CancellationToken.None)));

        return values;
    }

    // HybridCache writes to Redis after it returns the value
    private async Task WaitForRedisAsync()
    {
        string[] keys =
        [
            $"{_laptop.Id}", $"{_charger.Id}", $"{_electronics.Id}", $"{_laptops.Id}", $"{_gaming.Id}", $"{_red.Id}",
            "Products_P1", "Categories_P1", "Attributes_P1"
        ];

        foreach (string key in keys)
        {
            await _redis.WaitForAsync(key);
        }
    }

    private static string Describe<T>(ApiResponse<T> response) => Normalize(JsonSerializer.SerializeToNode(response))!.ToJsonString();

    // PostgreSQL stores times less precisely than .NET, writes 10 as 10.00, and returns lists in any order
    private static JsonNode? Normalize(JsonNode? node)
    {
        return node switch
        {
            JsonObject item => new JsonObject(item.Select(x => KeyValuePair.Create(x.Key, Normalize(x.Value)))),
            JsonArray list => new JsonArray([.. list.Select(Normalize).OrderBy(x => x?.ToJsonString(), StringComparer.Ordinal)]),
            JsonValue value when value.GetValueKind() == JsonValueKind.Number => JsonValue.Create(value.GetValue<decimal>().ToString("0.00", null)),
            JsonValue value when value.TryGetValue(out DateTime time) => JsonValue.Create(time.ToString("yyyy-MM-ddTHH:mm:ss.fff", null)),
            _ => node?.DeepClone()
        };
    }

    // --- Setup ---

    private sealed record Services(IProductService Products, ICategoryService Categories, IVariantAttributeService Attributes);

    private void StartApp()
    {
        ServiceCollection services = new();
        services.AddSingleton<IDistributedCache>(_redis);
        services.AddHybridCache();
        _cache = services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    // Every request in the real app gets new services and a new context too. Only the cache is shared
    private Services CreateServices(bool isCached)
    {
        MainDbContext dbContext = postgres.CreateContext();
        _dbContexts.Add(dbContext);

        Services services = new(
            new ProductService(new ProductsRepository(dbContext, NullLogger<ProductsRepository>.Instance), NullLogger<ProductService>.Instance),
            new CategoryService(new CategoryRepository(dbContext, NullLogger<CategoryRepository>.Instance), NullLogger<CategoryService>.Instance),
            new VariantAttributeService(new VariantAttributeRepository(dbContext, NullLogger<VariantAttributeRepository>.Instance), NullLogger<VariantAttributeService>.Instance));

        return !isCached ? services : new Services(
            new CachedProductService(services.Products, _cache, NullLogger<CachedProductService>.Instance),
            new CachedCategoryService(services.Categories, _cache, NullLogger<CachedCategoryService>.Instance),
            new CachedVariantAttributeService(services.Attributes, _cache, NullLogger<CachedVariantAttributeService>.Instance));
    }

    private static Product CreateProduct(
        string slug, Category category, List<CreateProductMediaDto> media, List<CreateProductVariantDto> variants) =>
        new CreateProductDto(slug, slug, null, null, true, category.Id, media, variants).ToModel();

    private static CreateProductMediaDto Photo(string name) => new(Url(name), null, MediaType.Image, 0, false);

    private static string Url(string name) => $"https://cdn.example.com/{name}.jpg";

    private static UpdateProductDto ToUpdate(Product product) =>
        new(product.Title, product.Slug, null, null, true, product.CategoryId,
            [.. product.Media.Where(x => x.ProductVariantId is null).Select(ToUpdate)],
            [.. product.Variants.Select(x => new UpdateProductVariantDto(
                x.Id, x.Sku, x.BasePrice, null, [.. x.Media.Select(ToUpdate)], [.. x.VariantAttributes.Select(a => a.AttributeId)]))]);

    private static UpdateProductMediaDto ToUpdate(ProductMedia media) => new(media.Id, media.Url, null, media.Type, 0, false);
}