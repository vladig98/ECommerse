namespace ECommerce.Catalog.Apis;

public static class AttributeApis
{
    extension(IEndpointRouteBuilder router)
    {
        public IEndpointRouteBuilder MapAttributeEndpoints()
        {
            router.MapGet("/attributes", GetAttributesAsync)
                .WithName(nameof(GetAttributesAsync))
                .WithTags("Attributes")
                .WithSummary("List attributes")
                .WithDescription("Returns variant attributes, such as `Color: Red` or `Size: L`, one page at a time, newest first.")
                .Returns<PagedResult<VariantAttributeDto>>(StatusCodes.Status200OK, "The requested page of attributes. The list is empty when the page is past the end.")
                .Returns(StatusCodes.Status400BadRequest, "`pageNumber` is less than 1, or one of the parameters is not a whole number.")
                .Returns<string>(StatusCodes.Status500InternalServerError, ApiDocs.ServerError)
                .AllowAnonymous();

            router.MapPost("/attributes", CreateAttributeAsync)
                .WithName(nameof(CreateAttributeAsync))
                .WithTags("Attributes")
                .WithSummary("Create an attribute")
                .WithDescription(
                    "Creates an attribute that product variants can use, such as `Color: Red`. " +
                    "Each name and value pair must be unique. Upper and lower case are treated as the same in the name, but not in the value.")
                .Returns<VariantAttributeDto>(StatusCodes.Status201Created, "The attribute was created. The `Location` header contains its URL.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidBody)
                .Returns<string>(StatusCodes.Status500InternalServerError, "The name and value pair already exists, a value is missing or too long, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            router.MapGet("/attributes/{id}", GetAttributeAsync)
                .WithName(nameof(GetAttributeAsync))
                .WithTags("Attributes")
                .WithSummary("Get an attribute")
                .WithDescription("Returns one attribute by its ID.")
                .Returns<VariantAttributeDto>(StatusCodes.Status200OK, "The requested attribute.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidId)
                .Returns<string>(StatusCodes.Status404NotFound, "No attribute has this ID.")
                .Returns<string>(StatusCodes.Status500InternalServerError, ApiDocs.ServerError)
                .AllowAnonymous();

            router.MapPut("/attributes/{id}", UpdateAttributeAsync)
                .WithName(nameof(UpdateAttributeAsync))
                .WithTags("Attributes")
                .WithSummary("Update an attribute")
                .WithDescription(
                    "Replaces the name and value of an attribute. Every product variant that uses it is affected. " +
                    "Send the current version in `If-Match`. The update is rejected if the attribute changed since you read it.")
                .Returns<VariantAttributeDto>(StatusCodes.Status200OK, "The updated attribute, with its new version.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidUpdate)
                .Returns<string>(StatusCodes.Status404NotFound, "No attribute has this ID.")
                .Returns<string>(StatusCodes.Status412PreconditionFailed, ApiDocs.VersionMismatch)
                .Returns<string>(StatusCodes.Status500InternalServerError, "The name and value pair already exists, a value is missing or too long, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            router.MapDelete("/attributes/{id}", DeleteAttributeAsync)
                .WithName(nameof(DeleteAttributeAsync))
                .WithTags("Attributes")
                .WithSummary("Delete an attribute")
                .WithDescription(
                    "Permanently deletes an attribute. An attribute that is used by a product variant cannot be deleted. " +
                    "Send the current version in `If-Match`.")
                .Returns<VariantAttributeDto>(StatusCodes.Status200OK, "The attribute was deleted. The body contains its last state.")
                .Returns(StatusCodes.Status400BadRequest, ApiDocs.InvalidDelete)
                .Returns<string>(StatusCodes.Status404NotFound, "No attribute has this ID.")
                .Returns<string>(StatusCodes.Status412PreconditionFailed, ApiDocs.VersionMismatch)
                .Returns<string>(StatusCodes.Status500InternalServerError, "The attribute is used by a product variant, or an unexpected error occurred. The body contains a short message.")
                .AllowAnonymous();

            return router;
        }
    }

    private static async Task<IResult> GetAttributesAsync(
            [FromKeyedServices(KeyedServices.CachedAttributeService)] IVariantAttributeService attributeService,
            HttpContext context,
            CancellationToken token,
            [FromQuery, Description(ApiDocs.PageNumber)] int pageNumber = 1,
            [FromQuery, Description(ApiDocs.PageSize)] int pageSize = 100)
    {
        string username = context.GetUsername();
        ApiResponse<PagedResult<VariantAttributeDto>> response = await attributeService.GetAllAsync(username, pageNumber, pageSize, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> GetAttributeAsync(
        [FromRoute, Description("The ID of the attribute.")] Guid id,
        [FromKeyedServices(KeyedServices.CachedAttributeService)] IVariantAttributeService attributeService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<VariantAttributeDto> response = await attributeService.GetAsync(username, id, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> CreateAttributeAsync(
        [FromBody] CreateVariantAttributeDto dto,
        [FromKeyedServices(KeyedServices.CachedAttributeService)] IVariantAttributeService attributeService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<VariantAttributeDto> response = await attributeService.CreateAsync(username, dto, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.CreatedAtRoute(
            value: response.Data,
            routeName: nameof(GetAttributeAsync),
            routeValues: new { id = response.Data!.Id }
        );
    }

    private static async Task<IResult> UpdateAttributeAsync(
        [FromRoute, Description("The ID of the attribute.")] Guid id,
        [FromHeader(Name = "If-Match"), Description(ApiDocs.IfMatch)] Guid version,
        [FromBody] UpdateVariantAttributeDto dto,
        [FromKeyedServices(KeyedServices.CachedAttributeService)] IVariantAttributeService attributeService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<VariantAttributeDto> response = await attributeService.UpdateAsync(username, id, version, dto, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }

    private static async Task<IResult> DeleteAttributeAsync(
        [FromRoute, Description("The ID of the attribute.")] Guid id,
        [FromHeader(Name = "If-Match"), Description(ApiDocs.IfMatch)] Guid version,
        [FromKeyedServices(KeyedServices.CachedAttributeService)] IVariantAttributeService attributeService,
        HttpContext context,
        CancellationToken token)
    {
        string username = context.GetUsername();
        ApiResponse<VariantAttributeDto> response = await attributeService.DeleteAsync(username, id, version, token);

        if (!string.IsNullOrWhiteSpace(response.Error))
        {
            return response.ToErrorResult();
        }

        return TypedResults.Ok(response.Data);
    }
}