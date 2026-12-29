namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class CachedProductServiceTests : CachedServiceTests<ProductDto>
{
    private readonly CreateProductDto _createDto = new("Laptop", "laptop", null, null, true, Id, [], []);
    private readonly UpdateProductDto _updateDto = new("Laptop", "laptop", null, null, true, Id, [], []);

    private readonly Mock<IProductService> _service = new();
    private CachedProductService _cachedService = null!;

    protected override Mock Service => _service;
    protected override string ItemKey => $"Product:Id:{Id}";

    protected override void CreateCachedService(HybridCache cache, ILogger logger)
    {
        Mock.Get(logger).Setup(x => x.ForContext<CachedProductService>()).Returns(logger);
        _cachedService = new CachedProductService(_service.Object, cache, logger);
    }

    protected override ProductDto CreateItem(string name) => new Product
    {
        Id = Id,
        Title = name,
        Slug = "laptop",
        Category = new Category { Id = Version, Name = "Laptops", Slug = "laptops" },
        Media = [new ProductMedia { Id = Id, Url = "https://cdn.example.com/laptop.jpg" }],
        Variants = [new ProductVariant { Id = Id, Sku = "SKU-1", BasePrice = 10.5m }]
    }.ToDto();

    protected override void SetupItem(ApiResponse<ProductDto> response)
    {
        _service.Setup(x => x.GetAsync(Username, Id, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.CreateAsync(Username, _createDto, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.UpdateAsync(Username, Id, Version, _updateDto, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.DeleteAsync(Username, Id, Version, It.IsAny<CancellationToken>())).ReturnsAsync(response);
    }

    protected override void SetupGet(Task<ApiResponse<ProductDto>> response) =>
        _service.Setup(x => x.GetAsync(Username, Id, It.IsAny<CancellationToken>())).Returns(response);

    protected override void SetupPage(int pageNumber, int itemsPerPage, ApiResponse<PagedResult<ProductDto>> response) =>
        _service.Setup(x => x.GetAllAsync(Username, pageNumber, itemsPerPage, It.IsAny<CancellationToken>())).ReturnsAsync(response);

    protected override Task<ApiResponse<ProductDto>> GetAsync() =>
        _cachedService.GetAsync(Username, Id, CancellationToken.None);

    protected override Task<ApiResponse<PagedResult<ProductDto>>> GetAllAsync(int pageNumber, int itemsPerPage) =>
        _cachedService.GetAllAsync(Username, pageNumber, itemsPerPage, CancellationToken.None);

    protected override Task<ApiResponse<ProductDto>> CreateAsync() =>
        _cachedService.CreateAsync(Username, _createDto, CancellationToken.None);

    protected override Task<ApiResponse<ProductDto>> UpdateAsync() =>
        _cachedService.UpdateAsync(Username, Id, Version, _updateDto, CancellationToken.None);

    protected override Task<ApiResponse<ProductDto>> DeleteAsync() =>
        _cachedService.DeleteAsync(Username, Id, Version, CancellationToken.None);

    // Clearing every product on each change would leave little in the cache
    [Fact]
    public async Task ChangingProductKeepsOtherProductsCached()
    {
        Guid otherId = Guid.NewGuid();
        ProductDto other = CreateItem("Other") with { Id = otherId };
        _service.Setup(x => x.GetAsync(Username, otherId, It.IsAny<CancellationToken>())).ReturnsAsync(ApiResponse<ProductDto>.Success(other));
        await _cachedService.GetAsync(Username, otherId, CancellationToken.None);

        SetupItem("Laptop");
        await CreateAsync();
        await UpdateAsync();
        await DeleteAsync();
        await _cachedService.GetAsync(Username, otherId, CancellationToken.None);

        _service.Verify(x => x.GetAsync(Username, otherId, It.IsAny<CancellationToken>()), Times.Once);
    }
}