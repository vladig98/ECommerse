namespace ECommerce.Catalog.Services;

public class CachedVariantAttributeService(
    [FromKeyedServices(KeyedServices.AttributeService)] IVariantAttributeService variantService,
    HybridCache hybridCache,
    ILogger logger) : IVariantAttributeService
{
    private static readonly CompositeFormat CategoryAttributeFormat = CompositeFormat.Parse(CacheKeys.AttributeKey);

    private static readonly CompositeFormat PaginatedAttributesFormat = CompositeFormat.Parse(CacheKeys.PaginatedAttributes);

    private readonly ILogger _logger = logger.ForContext<CachedVariantAttributeService>();

    public async Task<ApiResponse<VariantAttributeDto>> CreateAsync(string username, CreateVariantAttributeDto dto, CancellationToken token)
    {
        ApiResponse<VariantAttributeDto> response = await variantService.CreateAsync(username, dto, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        VariantAttributeDto attributeDto = response.Data!;

        try
        {
            string cacheKey = string.Format(provider: null, CategoryAttributeFormat, attributeDto.Id);
            await hybridCache.SetAsync(cacheKey, attributeDto, cancellationToken: token);
            await hybridCache.RemoveByTagAsync(CacheKeys.AllAttributesKey, cancellationToken: token);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Attribute '{attributeId}'", attributeDto.Id);
        }

        return response;
    }

    public async Task<ApiResponse<VariantAttributeDto>> DeleteAsync(string username, Guid id, Guid version, CancellationToken token)
    {
        ApiResponse<VariantAttributeDto> response = await variantService.DeleteAsync(username, id, version, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        VariantAttributeDto attributeDto = response.Data!;

        try
        {
            string cacheKey = string.Format(provider: null, CategoryAttributeFormat, attributeDto.Id);
            // Together, so that a failure of one doesn't skip the other. Without Redis, both still clear the memory of the app
            await Task.WhenAll(
                hybridCache.RemoveAsync(cacheKey, cancellationToken: token).AsTask(),
                hybridCache.RemoveByTagAsync(CacheKeys.AllAttributesKey, cancellationToken: token).AsTask());
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Attribute '{attributeId}'", attributeDto.Id);
        }

        return response;
    }

    public async Task<ApiResponse<PagedResult<VariantAttributeDto>>> GetAllAsync(string username, int pageNumber = 1, int itemsPerPage = 100, CancellationToken token = default)
    {
        string cacheKey = string.Format(provider: null, PaginatedAttributesFormat, pageNumber, itemsPerPage);

        try
        {
            PagedResult<VariantAttributeDto> response = await hybridCache.GetOrCreateAsync(
               key: cacheKey,
               factory: async (ct) =>
               {
                   ApiResponse<PagedResult<VariantAttributeDto>> dbVariantResponse = await variantService.GetAllAsync(username, pageNumber, itemsPerPage, ct);
                   if (dbVariantResponse is not { Data: not null })
                   {
                       throw new CacheFactoryException<PagedResult<VariantAttributeDto>>(dbVariantResponse);
                   }

                   return dbVariantResponse.Data;
               },
               tags: [CacheKeys.AllAttributesKey],
               cancellationToken: token);

            return ApiResponse<PagedResult<VariantAttributeDto>>.Success(response);
        }
        catch (CacheFactoryException<PagedResult<VariantAttributeDto>> cfe)
        {
            return cfe.ApiResponse;
        }
    }

    public async Task<ApiResponse<VariantAttributeDto>> GetAsync(string username, Guid id, CancellationToken token)
    {
        string cacheKey = string.Format(provider: null, CategoryAttributeFormat, id);

        try
        {
            VariantAttributeDto response = await hybridCache.GetOrCreateAsync(
               key: cacheKey,
               factory: async (ct) =>
               {
                   ApiResponse<VariantAttributeDto> dbVariantResponse = await variantService.GetAsync(username, id, ct);
                   if (dbVariantResponse is not { Data: not null })
                   {
                       throw new CacheFactoryException<VariantAttributeDto>(dbVariantResponse);
                   }

                   return dbVariantResponse.Data;
               },
               cancellationToken: token);

            return ApiResponse<VariantAttributeDto>.Success(response);
        }
        catch (CacheFactoryException<VariantAttributeDto> cfe)
        {
            return cfe.ApiResponse;
        }
    }

    public async Task<ApiResponse<VariantAttributeDto>> UpdateAsync(string username, Guid id, Guid version, UpdateVariantAttributeDto dto, CancellationToken token)
    {
        ApiResponse<VariantAttributeDto> response = await variantService.UpdateAsync(username, id, version, dto, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        VariantAttributeDto attributeDto = response.Data!;

        try
        {
            string cacheKey = string.Format(provider: null, CategoryAttributeFormat, attributeDto.Id);
            await hybridCache.SetAsync(cacheKey, attributeDto, cancellationToken: token);

            // Products contain their attributes. Only an update matters to them, because an attribute that is in use can't be deleted
            await Task.WhenAll(
                hybridCache.RemoveByTagAsync(CacheKeys.AllAttributesKey, cancellationToken: token).AsTask(),
                hybridCache.RemoveByTagAsync(CacheKeys.ProductContentsKey, cancellationToken: token).AsTask());
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Attribute '{attributeId}'", attributeDto.Id);
        }

        return response;
    }
}