namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class CachedVariantAttributeServiceTests : CachedServiceTests<VariantAttributeDto>
{
    private readonly CreateVariantAttributeDto _createDto = new("Color", "Red");
    private readonly UpdateVariantAttributeDto _updateDto = new("Color", "Red");

    private readonly Mock<IVariantAttributeService> _service = new();
    private CachedVariantAttributeService _cachedService = null!;

    protected override Mock Service => _service;
    protected override string ItemKey => $"Attribute:Id:{Id}";

    protected override void CreateCachedService(HybridCache cache, ILogger logger)
    {
        Mock.Get(logger).Setup(x => x.ForContext<CachedVariantAttributeService>()).Returns(logger);
        _cachedService = new CachedVariantAttributeService(_service.Object, cache, logger);
    }

    protected override VariantAttributeDto CreateItem(string name) => new VariantAttributeModel { Id = Id, Name = name, Value = "Red" }.ToDto();

    protected override void SetupItem(ApiResponse<VariantAttributeDto> response)
    {
        _service.Setup(x => x.GetAsync(Username, Id, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.CreateAsync(Username, _createDto, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.UpdateAsync(Username, Id, Version, _updateDto, It.IsAny<CancellationToken>())).ReturnsAsync(response);
        _service.Setup(x => x.DeleteAsync(Username, Id, Version, It.IsAny<CancellationToken>())).ReturnsAsync(response);
    }

    protected override void SetupGet(Task<ApiResponse<VariantAttributeDto>> response) =>
        _service.Setup(x => x.GetAsync(Username, Id, It.IsAny<CancellationToken>())).Returns(response);

    protected override void SetupPage(int pageNumber, int itemsPerPage, ApiResponse<PagedResult<VariantAttributeDto>> response) =>
        _service.Setup(x => x.GetAllAsync(Username, pageNumber, itemsPerPage, It.IsAny<CancellationToken>())).ReturnsAsync(response);

    protected override Task<ApiResponse<VariantAttributeDto>> GetAsync() =>
        _cachedService.GetAsync(Username, Id, CancellationToken.None);

    protected override Task<ApiResponse<PagedResult<VariantAttributeDto>>> GetAllAsync(int pageNumber, int itemsPerPage) =>
        _cachedService.GetAllAsync(Username, pageNumber, itemsPerPage, CancellationToken.None);

    protected override Task<ApiResponse<VariantAttributeDto>> CreateAsync() =>
        _cachedService.CreateAsync(Username, _createDto, CancellationToken.None);

    protected override Task<ApiResponse<VariantAttributeDto>> UpdateAsync() =>
        _cachedService.UpdateAsync(Username, Id, Version, _updateDto, CancellationToken.None);

    protected override Task<ApiResponse<VariantAttributeDto>> DeleteAsync() =>
        _cachedService.DeleteAsync(Username, Id, Version, CancellationToken.None);
}