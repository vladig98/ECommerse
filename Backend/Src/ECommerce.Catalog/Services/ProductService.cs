namespace ECommerce.Catalog.Services;

public class ProductService(
    IProductsRepository productRepository, 
    ILogger logger) : IProductService
{
    private readonly ILogger _logger = logger.ForContext<ProductService>();

    public async Task<ApiResponse<ProductDto>> CreateAsync(string username, CreateProductDto dto, CancellationToken token)
    {
        try
        {
            Product product = dto.ToModel();

            Product createdProduct = await productRepository.AddAsync(product, token);
            ProductDto productDto = createdProduct.ToDto();

            _logger.Information("Successfully created product '{ProductTitle}'. User: '{Username}'", product.Title, username);

            return ApiResponse<ProductDto>.Success(productDto);
        }
        catch (DbUpdateException dbEx) when (dbEx.IsConstraintViolation)
        {
            _logger.Error(dbEx, "Database constraint violation while saving product '{ProductTitle}'. User: '{Username}'", dto.Title, username);
            return dbEx.ToResponse<ProductDto>(
                duplicateError: "The slug, a SKU or a GTIN is already in use.",
                missingError: "The category or an attribute does not exist.");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected failure while committing product '{ProductTitle}' to the database. User: '{Username}'", dto.Title, username);
            return ApiResponse<ProductDto>.Failure("An unexpected error occurred while processing your request. Please try again later.");
        }
    }

    public async Task<ApiResponse<ProductDto>> DeleteAsync(string username, Guid id, Guid version, CancellationToken token)
    {
        try
        {
            Product? product = await productRepository.DeleteAsync(id, version, token);
            if (product is null)
            {
                _logger.Warning("Delete aborted: Product '{ProductId}' was not found. User: '{Username}'.", id, username);
                return ApiResponse<ProductDto>.NotFound("The requested product could not be found. It may have already been removed.");
            }

            ProductDto deletedDto = product.ToDto();

            _logger.Information("Successfully deleted product '{ProductTitle}' (ID: {ProductId}). User: '{Username}'.", product.Title, id, username);

            return ApiResponse<ProductDto>.Success(deletedDto);
        }
        catch (DbUpdateConcurrencyException conflict)
        {
            _logger.Error(conflict, "Concurrency error while deleting product '{ProductId}'. User: '{Username}'", id, username);
            return ApiResponse<ProductDto>.VersionMismatch("The product has been modified by another process. Please refresh and try again.");
        }
        catch (DbUpdateException dbEx) when (dbEx.IsStillInUse)
        {
            _logger.Error(dbEx, "Database constraint violation while deleting product '{ProductId}'. User: '{Username}'", id, username);
            return ApiResponse<ProductDto>.Conflict("This product cannot be deleted because it is currently referenced by other records in the system.");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected failure while committing deletion of product '{ProductId}' to the database. User: '{Username}'", id, username);
            return ApiResponse<ProductDto>.Failure("An unexpected error occurred while processing the deletion. Please try again later.");
        }
    }

    public async Task<ApiResponse<PagedResult<ProductDto>>> GetAllAsync(string username, int pageNumber = 1, int itemsPerPage = 100, CancellationToken token = default)
    {
        if (pageNumber < 1 || itemsPerPage < 1)
        {
            _logger.Warning("Read aborted: Page {Page} with {ItemsPerPage} products per page is invalid. User: '{Username}'", pageNumber, itemsPerPage, username);
            return ApiResponse<PagedResult<ProductDto>>.BadRequest("The page number and page size must be 1 or greater.");
        }

        try
        {
            PagedResult<Product> pagedModels = await productRepository.GetAllAsync(pageNumber, itemsPerPage, token);

            List<ProductDto> dtos = [.. pagedModels.Items.Select(x => x.ToDto())];

            PagedResult<ProductDto> pagedDtos = new(
                dtos,
                pagedModels.TotalCount,
                pagedModels.PageNumber,
                pagedModels.ItemsPerPage,
                pagedModels.TotalPages
            );

            _logger.Debug("User '{Username}' retrieved page {Page} of products. Total count: {TotalCount}", username, pageNumber, pagedModels.TotalCount);

            return ApiResponse<PagedResult<ProductDto>>.Success(pagedDtos);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Database failure while retrieving all products. User: '{Username}'", username);
            return ApiResponse<PagedResult<ProductDto>>.Failure("An unexpected error occurred while retrieving the data.");
        }
    }

    public async Task<ApiResponse<ProductDto>> GetAsync(string username, Guid id, CancellationToken token)
    {
        try
        {
            Product? product = await productRepository.GetAsync(id, token);
            if (product is null)
            {
                _logger.Warning("Read aborted: Product '{ProductId}' was not found. User: '{Username}'", id, username);
                return ApiResponse<ProductDto>.NotFound($"The requested product with ID '{id}' could not be found.");
            }

            _logger.Debug("Retrieved product '{ProductId}'. User: '{Username}'", id, username);

            ProductDto dto = product.ToDto();
            return ApiResponse<ProductDto>.Success(dto);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Database failure while retrieving product '{ProductId}'. User: '{Username}'", id, username);
            return ApiResponse<ProductDto>.Failure("An unexpected error occurred while retrieving the data.");
        }
    }

    public async Task<ApiResponse<ProductDto>> UpdateAsync(string username, Guid id, Guid version, UpdateProductDto dto, CancellationToken token)
    {
        try
        {
            Product? product = await productRepository.GetAsync(id, token);
            if (product is null)
            {
                _logger.Warning("Update aborted: Product '{ProductId}' was not found. User: '{Username}'.", id, username);
                return ApiResponse<ProductDto>.NotFound("The requested product could not be found.");
            }

            List<Guid> invalidIds = product.GetInvalidIds(dto);
            if (invalidIds.Count > 0)
            {
                _logger.Warning("Update aborted: Product '{ProductId}' received unknown or repeated IDs {InvalidIds}. User: '{Username}'.", id, invalidIds, username);
                return ApiResponse<ProductDto>.BadRequest($"These media or variant IDs do not belong here or are sent more than once: {string.Join(", ", invalidIds)}.");
            }

            product.Update(dto);
            Product updatedProduct = await productRepository.UpdateAsync(product, version, token);

            _logger.Information("Successfully updated product '{ProductTitle}' (ID: {ProductId}). User: '{Username}'.", updatedProduct.Title, id, username);

            return ApiResponse<ProductDto>.Success(updatedProduct.ToDto());
        }
        catch (DbUpdateConcurrencyException conflict)
        {
            _logger.Error(conflict, "Concurrency update error while saving product '{ProductId}'. User: '{Username}'", id, username);
            return ApiResponse<ProductDto>.VersionMismatch("The entity has been modified by another process. Please try again.");
        }
        catch (DbUpdateException dbEx) when (dbEx.IsConstraintViolation)
        {
            _logger.Error(dbEx, "Database constraint violation while saving product '{ProductId}'. User: '{Username}'", id, username);
            return dbEx.ToResponse<ProductDto>(
                duplicateError: "The slug, a SKU or a GTIN is already in use.",
                missingError: "The category or an attribute does not exist.");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected failure while committing product '{ProductId}' to the database. User: '{Username}'", id, username);
            return ApiResponse<ProductDto>.Failure("An unexpected error occurred while processing your request. Please try again later.");
        }
    }
}