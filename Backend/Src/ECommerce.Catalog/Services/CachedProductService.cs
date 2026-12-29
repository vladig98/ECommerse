namespace ECommerce.Catalog.Services;

public class CachedProductService(
    [FromKeyedServices(KeyedServices.ProductService)] IProductService productService,
    HybridCache hybridCache,
    ILogger logger) : IProductService
{
    private static readonly CompositeFormat ProductKeyFormat = CompositeFormat.Parse(CacheKeys.ProductKey);

    private static readonly CompositeFormat PaginatedProductsFormat = CompositeFormat.Parse(CacheKeys.PaginatedProducts);

    private readonly ILogger _logger = logger.ForContext<CachedProductService>();

    public async Task<ApiResponse<ProductDto>> CreateAsync(string username, CreateProductDto dto, CancellationToken token)
    {
        ApiResponse<ProductDto> response = await productService.CreateAsync(username, dto, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        ProductDto productDto = response.Data!;

        try
        {
            await hybridCache.SetAsync(
                string.Format(null, ProductKeyFormat, productDto.Id),
                productDto,
                tags: [CacheKeys.ProductContentsKey],
                cancellationToken: token);
            await hybridCache.RemoveByTagAsync(CacheKeys.AllProductsKey, cancellationToken: token);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Product '{ProductId}'", productDto.Id);
        }

        return response;
    }

    public async Task<ApiResponse<ProductDto>> DeleteAsync(string username, Guid id, Guid version, CancellationToken token)
    {
        ApiResponse<ProductDto> response = await productService.DeleteAsync(username, id, version, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        ProductDto productDto = response.Data!;

        try
        {
            // Together, so that a failure of one doesn't skip the other. Without Redis, both still clear the memory of the app
            await Task.WhenAll(
                hybridCache.RemoveAsync(string.Format(null, ProductKeyFormat, productDto.Id), cancellationToken: token).AsTask(),
                hybridCache.RemoveByTagAsync(CacheKeys.AllProductsKey, cancellationToken: token).AsTask());
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Product '{ProductId}'", productDto.Id);
        }

        return response;
    }

    public async Task<ApiResponse<PagedResult<ProductDto>>> GetAllAsync(string username, int pageNumber = 1, int itemsPerPage = 100, CancellationToken token = default)
    {
        string cacheKey = string.Format(null, PaginatedProductsFormat, pageNumber, itemsPerPage);

        try
        {
            PagedResult<ProductDto> response = await hybridCache.GetOrCreateAsync(
               key: cacheKey,
               factory: async (ct) =>
               {
                   ApiResponse<PagedResult<ProductDto>> dbProductResponse = await productService.GetAllAsync(username, pageNumber, itemsPerPage, ct);
                   if (dbProductResponse is not { Data: not null })
                   {
                       throw new CacheFactoryException<PagedResult<ProductDto>>(dbProductResponse);
                   }

                   return dbProductResponse.Data;
               },
               tags: [CacheKeys.AllProductsKey, CacheKeys.ProductContentsKey],
               cancellationToken: token);

            return ApiResponse<PagedResult<ProductDto>>.Success(response);
        }
        catch (CacheFactoryException<PagedResult<ProductDto>> cfe)
        {
            return cfe.ApiResponse;
        }
    }

    public async Task<ApiResponse<ProductDto>> GetAsync(string username, Guid id, CancellationToken token)
    {
        string cacheKey = string.Format(null, ProductKeyFormat, id);

        try
        {
            ProductDto response = await hybridCache.GetOrCreateAsync(
               key: cacheKey,
               factory: async (ct) =>
               {
                   ApiResponse<ProductDto> dbProductResponse = await productService.GetAsync(username, id, ct);
                   if (dbProductResponse is not { Data: not null })
                   {
                       throw new CacheFactoryException<ProductDto>(dbProductResponse);
                   }

                   return dbProductResponse.Data;
               },
               tags: [CacheKeys.ProductContentsKey],
               cancellationToken: token);

            return ApiResponse<ProductDto>.Success(response);
        }
        catch (CacheFactoryException<ProductDto> cfe)
        {
            return cfe.ApiResponse;
        }
    }

    public async Task<ApiResponse<ProductDto>> UpdateAsync(string username, Guid id, Guid version, UpdateProductDto dto, CancellationToken token)
    {
        ApiResponse<ProductDto> response = await productService.UpdateAsync(username, id, version, dto, token);
        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response;
        }

        ProductDto productDto = response.Data!;

        try
        {
            await hybridCache.SetAsync(
                string.Format(null, ProductKeyFormat, productDto.Id),
                productDto,
                tags: [CacheKeys.ProductContentsKey],
                cancellationToken: token);
            await hybridCache.RemoveByTagAsync(CacheKeys.AllProductsKey, cancellationToken: token);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to update cache for Product '{ProductId}'", productDto.Id);
        }

        return response;
    }
}
