namespace ECommerce.Catalog.Apis;

public static class ProductApis
{
    extension(IEndpointRouteBuilder router)
    {
        public IEndpointRouteBuilder MapProductEndpoints()
        {
            router.MapGet("/products", GetProductsAsync)
                .WithName(nameof(GetProductsAsync))
                .WithTags("Products")
                .WithSummary("List products")
                .WithDescription(
                    "Returns products one page at a time, newest first, with their category, media and variants. Inactive products are included. " +
                    "A page number below 1 returns the first page.")
                .Returns<PagedResult<ProductDto>>(StatusCodes.Status200OK, "The requested page of products. The list is empty when the page is past the end.")
                .Returns(StatusCodes.Status400BadRequest, "`pageNumber` or `pageSize` is not a whole number.")
                .Returns<string>(StatusCodes.Status500InternalServerError, ApiDocs.ServerError)
                .AllowAnonymous();

            router.MapPost("/products", CreateProductAsync)
                .WithName(nameof(CreateProductAsync))
                .WithTags("Products")
                .WithSummary("Create a product")
                .WithDescription(
                    "Creates a product together with its media and variants. The category and all attributes must already exist. " +
                    "The slug must be unique, and so must each SKU and GTIN across all products.")
                .Returns<ProductDto>(StatusCodes.Status201Created, "The product was created. The `Location` header contains its URL.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidBody + " Also returned when a variant has the same attribute twice.")
                .Returns<string>(StatusCodes.Status500InternalServerError, "A slug, SKU or GTIN already exists, the category or an attribute does not exist, a value is missing or too long, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            router.MapGet("/products/{id}", GetProductAsync)
                .WithName(nameof(GetProductAsync))
                .WithTags("Products")
                .WithSummary("Get a product")
                .WithDescription("Returns one product by its ID, with its category, media, variants and schema.org data. Inactive products are also returned.")
                .Returns<ProductDto>(StatusCodes.Status200OK, "The requested product.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidId)
                .Returns<string>(StatusCodes.Status404NotFound, "No product has this ID.")
                .Returns<string>(StatusCodes.Status500InternalServerError, ApiDocs.ServerError)
                .AllowAnonymous();

            router.MapPut("/products/{id}", UpdateProductAsync)
                .WithName(nameof(UpdateProductAsync))
                .WithTags("Products")
                .WithSummary("Update a product")
                .WithDescription(
                    "Replaces a product, including its media and variants. Existing media and variants that you leave out are removed. " +
                    "To add a new one, set its ID to `00000000-0000-0000-0000-000000000000`. All other IDs must already belong to the product. " +
                    "Send the current version in `If-Match`. The update is rejected if the product changed since you read it.")
                .Returns<ProductDto>(StatusCodes.Status200OK, "The updated product, with its new version.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidUpdate + " Also returned when a media or variant ID does not belong to the product or is sent twice, or when a variant has the same attribute twice.")
                .Returns<string>(StatusCodes.Status404NotFound, "No product has this ID.")
                .Returns<string>(StatusCodes.Status412PreconditionFailed, ApiDocs.VersionMismatch)
                .Returns<string>(StatusCodes.Status500InternalServerError, "A slug, SKU or GTIN already exists, the category or an attribute does not exist, a value is missing or too long, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            router.MapDelete("/products/{id}", DeleteProductAsync)
                .WithName(nameof(DeleteProductAsync))
                .WithTags("Products")
                .WithSummary("Delete a product")
                .WithDescription(
                    "Permanently deletes a product, including its media and variants. " +
                    "Send the current version in `If-Match`.")
                .Returns<ProductDto>(StatusCodes.Status200OK, "The product was deleted. The body contains its last state.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidDelete)
                .Returns<string>(StatusCodes.Status404NotFound, "No product has this ID.")
                .Returns<string>(StatusCodes.Status412PreconditionFailed, ApiDocs.VersionMismatch)
                .Returns<string>(StatusCodes.Status500InternalServerError, ApiDocs.ServerError)
                .AllowAnonymous();

            return router;
        }
    }

    private static async Task<IResult> GetProductsAsync(
            [FromKeyedServices(KeyedServices.CachedProductService)] IProductService productsService,
            HttpContext context,
            CancellationToken token,
            [FromQuery, Description(ApiDocs.PageNumber)] int pageNumber = 1,
            [FromQuery, Description(ApiDocs.PageSize)] int pageSize = 100)
    {
        string username = context.GetUsername();
        ApiResponse<PagedResult<ProductDto>> response = await productsService.GetAllAsync(username, pageNumber, pageSize, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> GetProductAsync(
        [FromRoute, Description("The ID of the product.")] Guid id,
        [FromKeyedServices(KeyedServices.CachedProductService)] IProductService productsService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<ProductDto> response = await productsService.GetAsync(username, id, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> CreateProductAsync(
        [FromBody] CreateProductDto dto,
        [FromKeyedServices(KeyedServices.CachedProductService)] IProductService productsService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<ProductDto> response = await productsService.CreateAsync(username, dto, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.CreatedAtRoute(
            value: response.Data,
            routeName: nameof(GetProductAsync),
            routeValues: new { id = response.Data!.Id }
        );
    }

    private static async Task<IResult> UpdateProductAsync(
        [FromRoute, Description("The ID of the product.")] Guid id,
        [FromHeader(Name = "If-Match"), Description(ApiDocs.IfMatch)] Guid version,
        [FromBody] UpdateProductDto dto,
        [FromKeyedServices(KeyedServices.CachedProductService)] IProductService productsService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<ProductDto> response = await productsService.UpdateAsync(username, id, version, dto, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> DeleteProductAsync(
        [FromRoute, Description("The ID of the product.")] Guid id,
        [FromHeader(Name = "If-Match"), Description(ApiDocs.IfMatch)] Guid version,
        [FromKeyedServices(KeyedServices.CachedProductService)] IProductService productsService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<ProductDto> response = await productsService.DeleteAsync(username, id, version, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }
}
