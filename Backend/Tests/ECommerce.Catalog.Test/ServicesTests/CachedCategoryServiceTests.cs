namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class CachedCategoryServiceTests : CachedServiceTests<CategoryDto>
{
    private readonly CreateCategoryDto _createDto = new("Laptops", "laptops");
    private readonly UpdateCategoryDto _updateDto = new("Laptops", "laptops", null);

    private readonly Mock<ICategoryService> _service = new();
    private CachedCategoryService _cachedService = null!;

    protected override Mock Service => _service;
    protected override string ItemKey => $"Category:Id:{Id}";

    protected override void CreateCachedService(HybridCache cache, ILogger logger)
    {
        Mock.Get(logger).Setup(x => x.ForContext<CachedCategoryService>()).Returns(logger);
        _cachedService = new CachedCategoryService(_service.Object, cache, logger);
    }

    protected override CategoryDto CreateItem(string name) => new Category { Id = Id, Name = name, Slug = "laptops" }.ToDto()!;

    protected override void SetupItem(ApiResponse<CategoryDto> response)
    {
        _service.Setup(x => x.GetAsync(Username, Id, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.CreateAsync(Username, _createDto, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.UpdateAsync(Username, Id, Version, _updateDto, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.DeleteAsync(Username, Id, Version, It.IsAny<CancellationToken>())).ReturnsAsync(response);
    }

    protected override void SetupGet(Task<ApiResponse<CategoryDto>> response) =>
        _service.Setup(x => x.GetAsync(Username, Id, It.IsAny<CancellationToken>())).Returns(response);

    protected override void SetupPage(int pageNumber, int itemsPerPage, ApiResponse<PagedResult<CategoryDto>> response) =>
        _service.Setup(x => x.GetAllAsync(Username, pageNumber, itemsPerPage, It.IsAny<CancellationToken>())).ReturnsAsync(response);

    protected override Task<ApiResponse<CategoryDto>> GetAsync() =>
        _cachedService.GetAsync(Username, Id, CancellationToken.None);

    protected override Task<ApiResponse<PagedResult<CategoryDto>>> GetAllAsync(int pageNumber, int itemsPerPage) =>
        _cachedService.GetAllAsync(Username, pageNumber, itemsPerPage, CancellationToken.None);

    protected override Task<ApiResponse<CategoryDto>> CreateAsync() =>
        _cachedService.CreateAsync(Username, _createDto, CancellationToken.None);

    protected override Task<ApiResponse<CategoryDto>> UpdateAsync() =>
        _cachedService.UpdateAsync(Username, Id, Version, _updateDto, CancellationToken.None);

    protected override Task<ApiResponse<CategoryDto>> DeleteAsync() =>
        _cachedService.DeleteAsync(Username, Id, Version, CancellationToken.None);

    // A cached category contains its parent and subcategories, so changing one makes the others outdated too
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangingCategoryClearsOtherCategories(bool isDeleted)
    {
        Guid parentId = Guid.NewGuid();
        CategoryDto oldParent = new Category { Id = parentId, Name = "Old parent", Slug = "parent" }.ToDto()!;
        CategoryDto newParent = oldParent with { Name = "New parent" };

        _service.SetupSequence(x => x.GetAsync(Username, parentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<CategoryDto>.Success(oldParent))
            .ReturnsAsync(ApiResponse<CategoryDto>.Success(newParent));
        await _cachedService.GetAsync(Username, parentId, CancellationToken.None);

        SetupItem("Child");
        await (isDeleted ? DeleteAsync() : UpdateAsync());

        ApiResponse<CategoryDto> response = await _cachedService.GetAsync(Username, parentId, CancellationToken.None);
        Assert.Equal("New parent", response.Data?.Name);
    }
}