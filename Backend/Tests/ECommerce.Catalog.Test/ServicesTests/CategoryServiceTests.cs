using Npgsql;

namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class CategoryServiceTests
{
    private const string Username = "testuser";

    private readonly Guid _version = Guid.NewGuid();
    private readonly Category _parent = new() { Name = "Electronics", Slug = "electronics" };
    private readonly Category _category = new() { Name = "Laptops", Slug = "laptops" };

    private readonly Mock<ICategoryRepository> _repository = new();
    private readonly CategoryService _service;

    // By default the repository finds and saves everything. Each test changes only what it is about
    public CategoryServiceTests()
    {
        _repository.Setup(x => x.AddAsync(It.IsAny<Category>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Category category, CancellationToken _) => category);
        _repository.Setup(x => x.GetAsync(_category.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_category);
        _repository.Setup(x => x.UpdateAsync(_category, _version, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_category);
        _repository.Setup(x => x.DeleteAsync(_category.Id, _version, It.IsAny<CancellationToken>()))
            .ReturnsAsync((_category, false));

        Mock<ILogger> logger = new();
        logger.Setup(x => x.ForContext<CategoryService>()).Returns(logger.Object);
        _service = new CategoryService(_repository.Object, logger.Object);
    }

    // --- Happy flows ---

    [Fact]
    public async Task CreateAsyncReturnsNewCategory()
    {
        ApiResponse<CategoryDto> response = await _service.CreateAsync(
            Username, new CreateCategoryDto("Phones", "phones", _parent.Id), CancellationToken.None);

        AssertSuccess(response, "Phones", "phones");
        _repository.Verify(x => x.AddAsync(
            It.Is<Category>(c => c.Id == response.Data!.Id && c.ParentCategoryId == _parent.Id), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetAsyncReturnsCategory()
    {
        ApiResponse<CategoryDto> response = await _service.GetAsync(Username, _category.Id, CancellationToken.None);

        AssertSuccess(response, "Laptops", "laptops");
    }

    [Fact]
    public async Task GetAllAsyncReturnsPage()
    {
        SetupPage(new PagedResult<Category>([_parent, _category], 12, 2, 5, 3));

        ApiResponse<PagedResult<CategoryDto>> response = await _service.GetAllAsync(Username, 2, 5, CancellationToken.None);

        Assert.Equal(ErrorCodes.None, response.Code);
        Assert.Equal(["Electronics", "Laptops"], response.Data!.Items.Select(x => x.Name));
        Assert.Equal((12, 2, 5, 3),
            (response.Data.TotalCount, response.Data.PageNumber, response.Data.ItemsPerPage, response.Data.TotalPages));
    }

    [Fact]
    public async Task UpdateAsyncReturnsChangedCategory()
    {
        ApiResponse<CategoryDto> response = await UpdateAsync(_parent.Id);

        AssertSuccess(response, "Notebooks", "notebooks");
        Assert.Equal(_parent.Id, _category.ParentCategoryId);
        _repository.Verify(x => x.UpdateAsync(_category, _version, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsyncReturnsDeletedCategory()
    {
        AssertSuccess(await RunAsync("delete"), "Laptops", "laptops");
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

    [Theory]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task ConcurrencyConflictReturnsVersionMismatch(string method)
    {
        SetupException(method, new DbUpdateConcurrencyException("Secret table details"));

        AssertError(await RunAsync(method), ErrorCodes.VersionMismatch, "modified by another process");
    }

    // --- Missing or in use ---

    [Theory]
    [InlineData("get")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task MissingCategoryReturnsNotFound(string method)
    {
        _repository.Setup(x => x.GetAsync(_category.Id, It.IsAny<CancellationToken>())).ReturnsAsync((Category?)null);
        _repository.Setup(x => x.DeleteAsync(_category.Id, _version, It.IsAny<CancellationToken>())).ReturnsAsync((null, false));

        AssertError(await RunAsync(method), ErrorCodes.NotFound, "could not be found");
        AssertNothingWasUpdated();
    }

    // DeleteAsyncReturnsDeletedCategory covers a category that is not in use
    [Fact]
    public async Task DeleteAsyncReturnsBadRequestWhenCategoryIsInUse()
    {
        _repository.Setup(x => x.DeleteAsync(_category.Id, _version, It.IsAny<CancellationToken>())).ReturnsAsync((null, true));

        AssertError(await RunAsync("delete"), ErrorCodes.Conflict, "still has subcategories or products");
    }

    // --- Pages ---

    [Theory]
    [InlineData(1, 0)]  // There are no categories at all
    [InlineData(99, 3)] // The page is past the end
    public async Task GetAllAsyncReturnsEmptyPage(int pageNumber, int totalCount)
    {
        SetupPage(new PagedResult<Category>([], totalCount, pageNumber, 10, totalCount));

        ApiResponse<PagedResult<CategoryDto>> response = await _service.GetAllAsync(Username, pageNumber, 10, CancellationToken.None);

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
        SetupPage(new PagedResult<Category>([], 0, pageNumber, itemsPerPage, 0));

        AssertError(await _service.GetAllAsync(Username, pageNumber, itemsPerPage, CancellationToken.None), ErrorCodes.BadRequest, "1 or greater");
        _repository.Verify(x => x.GetAllAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // --- Cycles ---

    [Fact]
    public async Task UpdateAsyncReturnsBadRequestWhenParentWouldCreateCycle()
    {
        _repository.Setup(x => x.WouldCreateCycleAsync(_category.Id, _parent.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        AssertError(await UpdateAsync(_parent.Id), ErrorCodes.BadRequest, "cannot be placed under itself");

        Assert.Equal("Laptops", _category.Name);
        AssertNothingWasUpdated();
    }

    // A cycle needs something below the new category, and nothing can be below an ID that didn't exist until now.
    // That only holds while the server picks the ID. If requests could send one, creating would need the same check as updating
    [Fact]
    public async Task CreateAsyncCannotCreateCycleBecauseTheIdIsAlwaysNew()
    {
        CreateCategoryDto dto = new("Phones", "phones", _parent.Id);

        ApiResponse<CategoryDto> first = await _service.CreateAsync(Username, dto, CancellationToken.None);
        ApiResponse<CategoryDto> second = await _service.CreateAsync(Username, dto, CancellationToken.None);

        Guid[] ids = [Guid.Empty, _parent.Id, first.Data!.Id, second.Data!.Id];
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.DoesNotContain(typeof(CreateCategoryDto).GetProperties(), x => x.Name == nameof(Category.Id));
    }

    // --- Helpers ---

    private Task<ApiResponse<CategoryDto>> RunAsync(string method)
    {
        return method switch
        {
            "create" => _service.CreateAsync(Username, new CreateCategoryDto("Phones", "phones"), CancellationToken.None),
            "get" => _service.GetAsync(Username, _category.Id, CancellationToken.None),
            "update" => UpdateAsync(null),
            "delete" => _service.DeleteAsync(Username, _category.Id, _version, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };
    }

    private Task<ApiResponse<CategoryDto>> UpdateAsync(Guid? parentId) =>
        _service.UpdateAsync(Username, _category.Id, _version, new UpdateCategoryDto("Notebooks", "notebooks", parentId), CancellationToken.None);

    private void SetupException(string method, Exception exception)
    {
        switch (method)
        {
            case "create":
                _repository.Setup(x => x.AddAsync(It.IsAny<Category>(), It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "get":
                _repository.Setup(x => x.GetAsync(_category.Id, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "update":
                _repository.Setup(x => x.UpdateAsync(_category, _version, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "delete":
                _repository.Setup(x => x.DeleteAsync(_category.Id, _version, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method));
        }
    }

    private void SetupPage(PagedResult<Category> page) =>
        _repository.Setup(x => x.GetAllAsync(page.PageNumber, page.ItemsPerPage, It.IsAny<CancellationToken>())).ReturnsAsync(page);

    private void AssertNothingWasUpdated() =>
        _repository.Verify(x => x.UpdateAsync(It.IsAny<Category>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    private static void AssertSuccess(ApiResponse<CategoryDto> response, string name, string slug)
    {
        Assert.Equal(ErrorCodes.None, response.Code);
        Assert.Null(response.Error);
        Assert.Equal((name, slug), (response.Data?.Name, response.Data?.Slug));
    }

    private static void AssertError<T>(ApiResponse<T> response, ErrorCodes code, string error)
    {
        Assert.Equal(code, response.Code);
        Assert.Null(response.Data);
        Assert.Contains(error, response.Error, StringComparison.Ordinal);

        // Details of the exception belong in the log, not in the response
        Assert.DoesNotContain("Secret", response.Error, StringComparison.Ordinal);
    }
}