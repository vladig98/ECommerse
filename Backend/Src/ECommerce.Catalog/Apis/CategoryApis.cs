namespace ECommerce.Catalog.Apis;

public static class CategoryApis
{
    extension(IEndpointRouteBuilder router)
    {
        public IEndpointRouteBuilder MapCategoryEndpoints()
        {
            router.MapGet("/categories", GetCategoriesAsync)
                .WithName(nameof(GetCategoriesAsync))
                .WithTags("Categories")
                .WithSummary("List categories")
                .WithDescription(
                    "Returns categories one page at a time, newest first. Each category includes its parent and its direct subcategories. " +
                    "A page number below 1 returns the first page.")
                .Returns<PagedResult<CategoryDto>>(StatusCodes.Status200OK, "The requested page of categories. The list is empty when the page is past the end.")
                .Returns(StatusCodes.Status400BadRequest, "`pageNumber` or `pageSize` is not a whole number.")
                .Returns<string>(StatusCodes.Status500InternalServerError, ApiDocs.ServerError)
                .AllowAnonymous();

            router.MapPost("/categories", CreateCategoryAsync)
                .WithName(nameof(CreateCategoryAsync))
                .WithTags("Categories")
                .WithSummary("Create a category")
                .WithDescription(
                    "Creates a category. Set `parentCategoryId` to place it under another category, or leave it empty for a top-level category. " +
                    "The slug must be unique.")
                .Returns<CategoryDto>(StatusCodes.Status201Created, "The category was created. The `Location` header contains its URL.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidBody)
                .Returns<string>(StatusCodes.Status500InternalServerError, "The slug already exists, the parent category does not exist, a value is missing or too long, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            router.MapGet("/categories/{id}", GetCategoryAsync)
                .WithName(nameof(GetCategoryAsync))
                .WithTags("Categories")
                .WithSummary("Get a category")
                .WithDescription("Returns one category by its ID, including its parent and its direct subcategories.")
                .Returns<CategoryDto>(StatusCodes.Status200OK, "The requested category.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidId)
                .Returns<string>(StatusCodes.Status404NotFound, "No category has this ID.")
                .Returns<string>(StatusCodes.Status500InternalServerError, ApiDocs.ServerError)
                .AllowAnonymous();

            router.MapPut("/categories/{id}", UpdateCategoryAsync)
                .WithName(nameof(UpdateCategoryAsync))
                .WithTags("Categories")
                .WithSummary("Update a category")
                .WithDescription(
                    "Replaces the name, slug and parent of a category. Send `parentCategoryId` as `null` to move it to the top level. " +
                    "Send the current version in `If-Match`. The update is rejected if the category changed since you read it.")
                .Returns<CategoryDto>(StatusCodes.Status200OK, "The updated category, with its new version.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidUpdate + " Also returned when the new parent is the category itself or one of its subcategories.")
                .Returns<string>(StatusCodes.Status404NotFound, "No category has this ID.")
                .Returns<string>(StatusCodes.Status412PreconditionFailed, ApiDocs.VersionMismatch)
                .Returns<string>(StatusCodes.Status500InternalServerError, "The slug already exists, the parent category does not exist, a value is missing or too long, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            router.MapDelete("/categories/{id}", DeleteCategoryAsync)
                .WithName(nameof(DeleteCategoryAsync))
                .WithTags("Categories")
                .WithSummary("Delete a category")
                .WithDescription(
                    "Permanently deletes a category. A category that has products or subcategories cannot be deleted. " +
                    "Send the current version in `If-Match`.")
                .Returns<CategoryDto>(StatusCodes.Status200OK, "The category was deleted. The body contains its last state.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidDelete)
                .Returns<string>(StatusCodes.Status404NotFound, "No category has this ID.")
                .Returns<string>(StatusCodes.Status412PreconditionFailed, ApiDocs.VersionMismatch)
                .Returns<string>(StatusCodes.Status500InternalServerError, "The category still has products or subcategories, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            return router;
        }
    }

    private static async Task<IResult> GetCategoriesAsync(
            [FromKeyedServices(KeyedServices.CachedCategoryService)] ICategoryService categoriesService,
            HttpContext context,
            CancellationToken token,
            [FromQuery, Description(ApiDocs.PageNumber)] int pageNumber = 1,
            [FromQuery, Description(ApiDocs.PageSize)] int pageSize = 100)
    {
        string username = context.GetUsername();
        ApiResponse<PagedResult<CategoryDto>> response = await categoriesService.GetAllAsync(username, pageNumber, pageSize, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> GetCategoryAsync(
        [FromRoute, Description("The ID of the category.")] Guid id,
        [FromKeyedServices(KeyedServices.CachedCategoryService)] ICategoryService categoriesService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<CategoryDto> response = await categoriesService.GetAsync(username, id, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> CreateCategoryAsync(
        [FromBody] CreateCategoryDto dto,
        [FromKeyedServices(KeyedServices.CachedCategoryService)] ICategoryService categoriesService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<CategoryDto> response = await categoriesService.CreateAsync(username, dto, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.CreatedAtRoute(
            value: response.Data,
            routeName: nameof(GetCategoryAsync),
            routeValues: new { id = response.Data!.Id }
        );
    }

    private static async Task<IResult> UpdateCategoryAsync(
        [FromRoute, Description("The ID of the category.")] Guid id,
        [FromHeader(Name = "If-Match"), Description(ApiDocs.IfMatch)] Guid version,
        [FromBody] UpdateCategoryDto dto,
        [FromKeyedServices(KeyedServices.CachedCategoryService)] ICategoryService categoriesService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<CategoryDto> response = await categoriesService.UpdateAsync(username, id, version, dto, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> DeleteCategoryAsync(
        [FromRoute, Description("The ID of the category.")] Guid id,
        [FromHeader(Name = "If-Match"), Description(ApiDocs.IfMatch)] Guid version,
        [FromKeyedServices(KeyedServices.CachedCategoryService)] ICategoryService categoriesService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<CategoryDto> response = await categoriesService.DeleteAsync(username, id, version, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }
}
