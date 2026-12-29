namespace ECommerce.Catalog.Services;

public class CachedCategoryService(
    [FromKeyedServices(KeyedServices.CategoryService)] ICategoryService categoryService,
    HybridCache hybridCache,
    ILogger logger) : ICategoryService
{
    private static readonly CompositeFormat CategoryKeyFormat = CompositeFormat.Parse(CacheKeys.CategoryKey);

    private static readonly CompositeFormat PaginatedCategoriesFormat = CompositeFormat.Parse(CacheKeys.PaginatedCategories);

    private readonly ILogger _logger = logger.ForContext<CachedCategoryService>();

    public async Task<ApiResponse<CategoryDto>> CreateAsync(string username, CreateCategoryDto dto, CancellationToken token)
    {
        ApiResponse<CategoryDto> response = await categoryService.CreateAsync(username, dto, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        CategoryDto categoryDto = response.Data!;

        try
        {
            // Other cached categories and products can contain this one, so clear them all before caching the new value
            await Task.WhenAll(
                hybridCache.RemoveByTagAsync(CacheKeys.AllCategoriesKey, cancellationToken: token).AsTask(),
                hybridCache.RemoveByTagAsync(CacheKeys.ProductContentsKey, cancellationToken: token).AsTask());

            await hybridCache.SetAsync(
                string.Format(null, CategoryKeyFormat, categoryDto.Id),
                categoryDto,
                tags: [CacheKeys.AllCategoriesKey],
                cancellationToken: token);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Category '{CategoryId}'", categoryDto.Id);
        }

        return response;
    }

    public async Task<ApiResponse<CategoryDto>> DeleteAsync(string username, Guid id, Guid version, CancellationToken token)
    {
        ApiResponse<CategoryDto> response = await categoryService.DeleteAsync(username, id, version, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        CategoryDto categoryDto = response.Data!;

        try
        {
            // Together, so that a failure of one doesn't skip the other. Without Redis, both still clear the memory of the app
            await Task.WhenAll(
                hybridCache.RemoveAsync(string.Format(null, CategoryKeyFormat, categoryDto.Id), cancellationToken: token).AsTask(),
                hybridCache.RemoveByTagAsync(CacheKeys.AllCategoriesKey, cancellationToken: token).AsTask(),
                hybridCache.RemoveByTagAsync(CacheKeys.ProductContentsKey, cancellationToken: token).AsTask());
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Category '{CategoryId}'", categoryDto.Id);
        }

        return response;
    }

    public async Task<ApiResponse<PagedResult<CategoryDto>>> GetAllAsync(string username, int pageNumber = 1, int itemsPerPage = 100, CancellationToken token = default)
    {
        string cacheKey = string.Format(null, PaginatedCategoriesFormat, pageNumber, itemsPerPage);

        try
        {
            PagedResult<CategoryDto> response = await hybridCache.GetOrCreateAsync(
               key: cacheKey,
               factory: async (ct) =>
               {
                   ApiResponse<PagedResult<CategoryDto>> dbCategoryResponse = await categoryService.GetAllAsync(username, pageNumber, itemsPerPage, ct);
                   if (dbCategoryResponse is not { Data: not null })
                   {
                       throw new CacheFactoryException<PagedResult<CategoryDto>>(dbCategoryResponse);
                   }

                   return dbCategoryResponse.Data;
               },
               tags: [CacheKeys.AllCategoriesKey],
               cancellationToken: token);

            return ApiResponse<PagedResult<CategoryDto>>.Success(response);
        }
        catch (CacheFactoryException<PagedResult<CategoryDto>> cfe)
        {
            return cfe.ApiResponse;
        }
    }

    public async Task<ApiResponse<CategoryDto>> GetAsync(string username, Guid id, CancellationToken token)
    {
        string cacheKey = string.Format(null, CategoryKeyFormat, id);

        try
        {
            CategoryDto response = await hybridCache.GetOrCreateAsync(
               key: cacheKey,
               factory: async (ct) =>
               {
                   ApiResponse<CategoryDto> dbCategoryResponse = await categoryService.GetAsync(username, id, ct);
                   if (dbCategoryResponse is not { Data: not null })
                   {
                       throw new CacheFactoryException<CategoryDto>(dbCategoryResponse);
                   }

                   return dbCategoryResponse.Data;
               },
               tags: [CacheKeys.AllCategoriesKey],
               cancellationToken: token);

            return ApiResponse<CategoryDto>.Success(response);
        }
        catch (CacheFactoryException<CategoryDto> cfe)
        {
            return cfe.ApiResponse;
        }
    }

    public async Task<ApiResponse<CategoryDto>> UpdateAsync(string username, Guid id, Guid version, UpdateCategoryDto dto, CancellationToken token)
    {
        ApiResponse<CategoryDto> response = await categoryService.UpdateAsync(username, id, version, dto, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        CategoryDto categoryDto = response.Data!;

        try
        {
            // Other cached categories and products can contain this one, so clear them all before caching the new value
            await Task.WhenAll(
                hybridCache.RemoveByTagAsync(CacheKeys.AllCategoriesKey, cancellationToken: token).AsTask(),
                hybridCache.RemoveByTagAsync(CacheKeys.ProductContentsKey, cancellationToken: token).AsTask());

            await hybridCache.SetAsync(
                string.Format(null, CategoryKeyFormat, categoryDto.Id),
                categoryDto,
                tags: [CacheKeys.AllCategoriesKey],
                cancellationToken: token);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Category '{CategoryId}'", categoryDto.Id);
        }

        return response;
    }
}