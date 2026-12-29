using Npgsql;

namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class ProductServiceTests
{
    private const string Username = "testuser";

    private readonly Guid _version = Guid.NewGuid();
    private readonly Category _category = new() { Name = "Laptops", Slug = "laptops" };

    // Has a photo, and two variants with a photo each
    private readonly Product _laptop;
    private readonly ProductMedia _photo = CreatePhoto("laptop");
    private readonly ProductVariant _silver = CreateVariant("SILVER");
    private readonly ProductVariant _black = CreateVariant("BLACK");

    private readonly Mock<IProductsRepository> _repository = new();
    private readonly ProductService _service;

    // By default the repository finds and saves everything. Each test changes only what it is about
    public ProductServiceTests()
    {
        _laptop = new Product
        {
            Title = "Laptop",
            Slug = "laptop",
            Category = _category,
            CategoryId = _category.Id,
            Variants = [_silver, _black],

            // EF also puts the photos of variants in the media of the product
            Media = [_photo, .. _silver.Media, .. _black.Media]
        };

        _repository.Setup(x => x.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product product, CancellationToken _) => product);
        _repository.Setup(x => x.GetAsync(_laptop.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_laptop);
        _repository.Setup(x => x.UpdateAsync(_laptop, _version, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_laptop);
        _repository.Setup(x => x.DeleteAsync(_laptop.Id, _version, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_laptop);

        Mock<ILogger> logger = new();
        logger.Setup(x => x.ForContext<ProductService>()).Returns(logger.Object);
        _service = new ProductService(_repository.Object, logger.Object);
    }

    // --- Happy flows ---

    [Fact]
    public async Task CreateAsyncReturnsNewProduct()
    {
        CreateProductMediaDto photo = new("https://cdn.example.com/phone.jpg", null, MediaType.Image, 0, false);
        CreateProductDto dto = new("Phone", "phone", null, null, true, _category.Id, [photo], [new("SKU-1", 10, null, [photo], [])]);

        ApiResponse<ProductDto> response = await _service.CreateAsync(Username, dto, CancellationToken.None);

        AssertSuccess(response, "Phone");
        Assert.Single(response.Data!.Media);
        Assert.Single(Assert.Single(response.Data.Variants).Media);
        _repository.Verify(x => x.AddAsync(
            It.Is<Product>(p => p.Id == response.Data.Id && p.CategoryId == _category.Id), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetAsyncReturnsProduct()
    {
        ApiResponse<ProductDto> response = await RunAsync("get");

        AssertSuccess(response, "Laptop");
        Assert.Equal("Laptops", response.Data!.Category?.Name);
        Assert.Equal(["SILVER", "BLACK"], response.Data.Variants.Select(x => x.Sku));
    }

    [Fact]
    public async Task GetAllAsyncReturnsPage()
    {
        SetupPage(new PagedResult<Product>([_laptop], 12, 2, 5, 3));

        ApiResponse<PagedResult<ProductDto>> response = await _service.GetAllAsync(Username, 2, 5, CancellationToken.None);

        Assert.Equal(ErrorCodes.None, response.Code);
        Assert.Equal("Laptop", Assert.Single(response.Data!.Items).Title);
        Assert.Equal((12, 2, 5, 3),
            (response.Data.TotalCount, response.Data.PageNumber, response.Data.ItemsPerPage, response.Data.TotalPages));
    }

    [Fact]
    public async Task UpdateAsyncReturnsChangedProduct()
    {
        AssertSuccess(await RunAsync("update"), "New title");

        _repository.Verify(x => x.UpdateAsync(_laptop, _version, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsyncReturnsDeletedProduct()
    {
        AssertSuccess(await RunAsync("delete"), "Laptop");
    }

    // --- Database errors ---

    // The connection fails, so nothing is wrong with the request
    [Theory]
    [InlineData("create")]
    [InlineData("get")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task DatabaseFailureReturnsGenericError(string method)
    {
        SetupException(method, new NpgsqlException("Secret connection details"));

        AssertError(await RunAsync(method), ErrorCodes.Generic, "unexpected error occurred");
    }

    [Fact]
    public async Task GetAllAsyncReturnsGenericErrorWhenDatabaseFails()
    {
        _repository.Setup(x => x.GetAllAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NpgsqlException("Secret connection details"));

        AssertError(await _service.GetAllAsync(Username, 1, 10, CancellationToken.None), ErrorCodes.Generic, "unexpected error occurred");
    }

    // Unique: slug, SKU or GTIN. Foreign key: category or attribute. Check: price, order or URL
    [Theory]
    [InlineData("create", PostgresErrorCodes.UniqueViolation, ErrorCodes.Conflict, "already in use")]
    [InlineData("create", PostgresErrorCodes.ForeignKeyViolation, ErrorCodes.BadRequest, "does not exist")]
    [InlineData("create", PostgresErrorCodes.CheckViolation, ErrorCodes.BadRequest, "A value is not allowed")]
    [InlineData("update", PostgresErrorCodes.UniqueViolation, ErrorCodes.Conflict, "already in use")]
    [InlineData("update", PostgresErrorCodes.ForeignKeyViolation, ErrorCodes.BadRequest, "does not exist")]
    [InlineData("update", PostgresErrorCodes.CheckViolation, ErrorCodes.BadRequest, "A value is not allowed")]
    [InlineData("delete", PostgresErrorCodes.RestrictViolation, ErrorCodes.Conflict, "referenced by other records")]
    [InlineData("delete", PostgresErrorCodes.ForeignKeyViolation, ErrorCodes.Conflict, "referenced by other records")]
    public async Task ConstraintViolationReturnsItsOwnError(string method, string sqlState, ErrorCodes code, string error)
    {
        PostgresException violation = new("Secret table details", "ERROR", "ERROR", sqlState);
        SetupException(method, new DbUpdateException("Secret table details", violation));

        AssertError(await RunAsync(method), code, error);
    }

    // EF throws the same exception as for a broken constraint, but the client did nothing wrong
    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task DeadlockOrTimeoutWhileSavingReturnsGenericError(string method)
    {
        PostgresException deadlock = new("Secret table details", "ERROR", "ERROR", PostgresErrorCodes.DeadlockDetected);

        foreach (Exception cause in new Exception[] { deadlock, new NpgsqlException("Secret table details", new TimeoutException()) })
        {
            SetupException(method, new DbUpdateException("Secret table details", cause));

            AssertError(await RunAsync(method), ErrorCodes.Generic, "unexpected error occurred");
        }
    }

    // ProductServiceConcurrencyTests runs two updates at the same time on a real database
    [Theory]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task ConcurrencyConflictReturnsVersionMismatch(string method)
    {
        SetupException(method, new DbUpdateConcurrencyException("Secret table details"));

        AssertError(await RunAsync(method), ErrorCodes.VersionMismatch, "modified by another process");
    }

    // --- Missing ---

    [Theory]
    [InlineData("get")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task MissingProductReturnsNotFound(string method)
    {
        _repository.Setup(x => x.GetAsync(_laptop.Id, It.IsAny<CancellationToken>())).ReturnsAsync((Product?)null);
        _repository.Setup(x => x.DeleteAsync(_laptop.Id, _version, It.IsAny<CancellationToken>())).ReturnsAsync((Product?)null);

        AssertError(await RunAsync(method), ErrorCodes.NotFound, "could not be found");
        AssertNothingWasUpdated();
    }

    // --- Pages ---

    [Theory]
    [InlineData(1, 0)]  // There are no products at all
    [InlineData(99, 3)] // The page is past the end
    public async Task GetAllAsyncReturnsEmptyPage(int pageNumber, int totalCount)
    {
        SetupPage(new PagedResult<Product>([], totalCount, pageNumber, 10, totalCount));

        ApiResponse<PagedResult<ProductDto>> response = await _service.GetAllAsync(Username, pageNumber, 10, CancellationToken.None);

        Assert.Equal(ErrorCodes.None, response.Code);
        Assert.Empty(response.Data!.Items);
        Assert.Equal(totalCount, response.Data.TotalCount);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    public async Task GetAllAsyncReturnsBadRequestForInvalidPage(int pageNumber, int itemsPerPage)
    {
        SetupPage(new PagedResult<Product>([], 0, pageNumber, itemsPerPage, 0));

        AssertError(await _service.GetAllAsync(Username, pageNumber, itemsPerPage, CancellationToken.None), ErrorCodes.BadRequest, "1 or greater");
        _repository.Verify(x => x.GetAllAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // --- IDs in an update ---

    // Every ID must belong to the product, or to the variant it is sent with. Ignoring one would drop data while reporting success
    [Theory]
    [InlineData("unknown variant")]
    [InlineData("same variant twice")]
    [InlineData("unknown product photo")]
    [InlineData("same product photo twice")]
    [InlineData("variant photo sent as product photo")]
    [InlineData("unknown variant photo")]
    [InlineData("same variant photo twice")]
    [InlineData("product photo sent as variant photo")]
    [InlineData("photo of another variant")]
    [InlineData("existing photo in a new variant")]
    public async Task UpdateAsyncReturnsBadRequestForInvalidIds(string scenario)
    {
        Guid unknownId = Guid.NewGuid();
        UpdateProductDto dto = ToUpdate(_laptop);
        UpdateProductMediaDto photo = dto.ProductMedia.Single();
        UpdateProductVariantDto silver = dto.ProductVariants[0];
        UpdateProductVariantDto black = dto.ProductVariants[1];
        UpdateProductMediaDto silverPhoto = silver.Media.Single();
        UpdateProductMediaDto blackPhoto = black.Media.Single();

        (Guid invalidId, UpdateProductDto invalidDto) = scenario switch
        {
            "unknown variant" => (unknownId, WithVariants(silver, black, silver with { Id = unknownId, Media = [] })),
            "same variant twice" => (silver.Id, WithVariants(silver, black, silver with { Media = [] })),
            "unknown product photo" => (unknownId, WithPhotos(photo, photo with { Id = unknownId })),
            "same product photo twice" => (photo.Id, WithPhotos(photo, photo)),
            "variant photo sent as product photo" => (silverPhoto.Id, WithPhotos(photo, silverPhoto)),
            "unknown variant photo" => (unknownId, WithSilverPhotos(silverPhoto, silverPhoto with { Id = unknownId })),
            "same variant photo twice" => (silverPhoto.Id, WithSilverPhotos(silverPhoto, silverPhoto)),
            "product photo sent as variant photo" => (photo.Id, WithSilverPhotos(silverPhoto, photo)),
            "photo of another variant" => (blackPhoto.Id, WithSilverPhotos(silverPhoto, blackPhoto)),
            "existing photo in a new variant" => (silverPhoto.Id, WithVariants(silver, black, silver with { Id = Guid.Empty })),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };

        // The message names only the wrong ID
        AssertError(await UpdateAsync(invalidDto), ErrorCodes.BadRequest, $"sent more than once: {invalidId}.");

        Assert.Equal("Laptop", _laptop.Title);
        AssertNothingWasUpdated();

        UpdateProductDto WithPhotos(params List<UpdateProductMediaDto> photos) => dto with { ProductMedia = photos };
        UpdateProductDto WithVariants(params List<UpdateProductVariantDto> variants) => dto with { ProductVariants = variants };
        UpdateProductDto WithSilverPhotos(params List<UpdateProductMediaDto> photos) => WithVariants(silver with { Media = photos }, black);
    }

    [Fact]
    public async Task UpdateAsyncAcceptsKnownIdsAndNewItems()
    {
        UpdateProductDto dto = ToUpdate(_laptop);
        UpdateProductVariantDto silver = dto.ProductVariants[0];

        // New items have no ID yet, so sending several of them is not a repeated ID
        UpdateProductMediaDto newPhoto = dto.ProductMedia.Single() with { Id = Guid.Empty };
        UpdateProductVariantDto newVariant = silver with { Id = Guid.Empty, Media = [newPhoto, newPhoto] };

        ApiResponse<ProductDto> response = await UpdateAsync(dto with
        {
            ProductMedia = [.. dto.ProductMedia, newPhoto, newPhoto],
            ProductVariants = [.. dto.ProductVariants, newVariant, newVariant]
        });

        AssertSuccess(response, "New title");
        Assert.Equal(3, response.Data!.Media.Count);
        Assert.Equal([1, 1, 2, 2], response.Data.Variants.Select(x => x.Media.Count));
        Assert.Contains(response.Data.Variants, x => x.Id == _silver.Id);
        Assert.Contains(response.Data.Variants, x => x.Id == _black.Id);
    }

    // --- Helpers ---

    private Task<ApiResponse<ProductDto>> RunAsync(string method)
    {
        return method switch
        {
            "create" => _service.CreateAsync(
                Username, new CreateProductDto("Phone", "phone", null, null, true, _category.Id, [], []), CancellationToken.None),
            "get" => _service.GetAsync(Username, _laptop.Id, CancellationToken.None),
            "update" => UpdateAsync(ToUpdate(_laptop)),
            "delete" => _service.DeleteAsync(Username, _laptop.Id, _version, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };
    }

    private Task<ApiResponse<ProductDto>> UpdateAsync(UpdateProductDto dto) =>
        _service.UpdateAsync(Username, _laptop.Id, _version, dto with { Title = "New title" }, CancellationToken.None);

    private void SetupException(string method, Exception exception)
    {
        switch (method)
        {
            case "create":
                _repository.Setup(x => x.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "get":
                _repository.Setup(x => x.GetAsync(_laptop.Id, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "update":
                _repository.Setup(x => x.UpdateAsync(_laptop, _version, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "delete":
                _repository.Setup(x => x.DeleteAsync(_laptop.Id, _version, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method));
        }
    }

    private void SetupPage(PagedResult<Product> page) =>
        _repository.Setup(x => x.GetAllAsync(page.PageNumber, page.ItemsPerPage, It.IsAny<CancellationToken>())).ReturnsAsync(page);

    private void AssertNothingWasUpdated() =>
        _repository.Verify(x => x.UpdateAsync(It.IsAny<Product>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    private static void AssertSuccess(ApiResponse<ProductDto> response, string title)
    {
        Assert.Equal(ErrorCodes.None, response.Code);
        Assert.Null(response.Error);
        Assert.Equal(title, response.Data?.Title);
    }

    private static void AssertError<T>(ApiResponse<T> response, ErrorCodes code, string error)
    {
        Assert.Equal(code, response.Code);
        Assert.Null(response.Data);
        Assert.Contains(error, response.Error, StringComparison.Ordinal);

        // Details of the exception belong in the log, not in the response
        Assert.DoesNotContain("Secret", response.Error, StringComparison.Ordinal);
    }

    private static ProductMedia CreatePhoto(string name) => new() { Url = $"https://cdn.example.com/{name}.jpg" };

    private static ProductVariant CreateVariant(string sku)
    {
        ProductVariant variant = new() { Sku = sku, BasePrice = 10 };
        ProductMedia photo = CreatePhoto(sku);
        photo.ProductVariantId = variant.Id;
        variant.Media = [photo];

        return variant;
    }

    private static UpdateProductDto ToUpdate(Product product) =>
        new(product.Title, product.Slug, null, null, true, product.CategoryId,
            [.. product.Media.Where(x => x.ProductVariantId is null).Select(ToUpdate)],
            [.. product.Variants.Select(x => new UpdateProductVariantDto(x.Id, x.Sku, x.BasePrice, null, [.. x.Media.Select(ToUpdate)], []))]);

    private static UpdateProductMediaDto ToUpdate(ProductMedia media) => new(media.Id, media.Url, null, media.Type, 0, false);
}