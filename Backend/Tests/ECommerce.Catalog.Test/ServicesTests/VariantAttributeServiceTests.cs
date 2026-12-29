using Npgsql;

namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class VariantAttributeServiceTests
{
    private const string Username = "testuser";

    private readonly Guid _version = Guid.NewGuid();
    private readonly VariantAttributeModel _red = new() { Name = "Color", Value = "Red" };

    private readonly Mock<IVariantAttributeRepository> _repository = new();
    private readonly VariantAttributeService _service;

    // By default the repository finds and saves everything. Each test changes only what it is about
    public VariantAttributeServiceTests()
    {
        _repository.Setup(x => x.AddAsync(It.IsAny<VariantAttributeModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VariantAttributeModel attribute, CancellationToken _) => attribute);
        _repository.Setup(x => x.GetAsync(_red.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_red);
        _repository.Setup(x => x.DeleteAsync(_red.Id, _version, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_red);

        Mock<ILogger> logger = new();
        logger.Setup(x => x.ForContext<VariantAttributeService>()).Returns(logger.Object);
        _service = new VariantAttributeService(_repository.Object, logger.Object);
    }

    // --- Happy flows ---

    [Fact]
    public async Task CreateAsyncReturnsNewAttribute()
    {
        ApiResponse<VariantAttributeDto> response = await RunAsync("create");

        AssertSuccess(response, "Size", "L");
        _repository.Verify(x => x.AddAsync(
            It.Is<VariantAttributeModel>(a => a.Id == response.Data!.Id && a.Name == "Size" && a.Value == "L"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetAsyncReturnsAttribute()
    {
        AssertSuccess(await RunAsync("get"), "Color", "Red");
    }

    [Fact]
    public async Task GetAllAsyncReturnsPage()
    {
        SetupPage(new PagedResult<VariantAttributeModel>([_red, new() { Name = "Size", Value = "L" }], 12, 2, 5, 3));

        ApiResponse<PagedResult<VariantAttributeDto>> response = await _service.GetAllAsync(Username, 2, 5, CancellationToken.None);

        Assert.Equal(ErrorCodes.None, response.Code);
        Assert.Equal(["Color: Red", "Size: L"], response.Data!.Items.Select(x => $"{x.Name}: {x.Value}"));
        Assert.Equal((12, 2, 5, 3),
            (response.Data.TotalCount, response.Data.PageNumber, response.Data.ItemsPerPage, response.Data.TotalPages));
    }

    // The second case saves the attribute with the name and value it already has
    [Theory]
    [InlineData("Shade", "Blue")]
    [InlineData("Color", "Red")]
    public async Task UpdateAsyncReturnsAttribute(string name, string value)
    {
        ApiResponse<VariantAttributeDto> response = await UpdateAsync(name, value);

        AssertSuccess(response, name, value);
        Assert.Equal(_red.Id, response.Data!.Id);
        _repository.Verify(x => x.UpdateAsync(_red, _version, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsyncReturnsDeletedAttribute()
    {
        AssertSuccess(await RunAsync("delete"), "Color", "Red");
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

    // The unique violation is what the database answers when another attribute has the same name and value.
    // VariantAttributeRepositoryTests checks that it really does
    [Theory]
    [InlineData("create", PostgresErrorCodes.UniqueViolation, ErrorCodes.Conflict, "already exists")]
    [InlineData("create", PostgresErrorCodes.CheckViolation, ErrorCodes.BadRequest, "A value is not allowed")]
    [InlineData("update", PostgresErrorCodes.UniqueViolation, ErrorCodes.Conflict, "already exists")]
    [InlineData("update", PostgresErrorCodes.CheckViolation, ErrorCodes.BadRequest, "A value is not allowed")]
    [InlineData("delete", PostgresErrorCodes.RestrictViolation, ErrorCodes.Conflict, "assigned to one or more product variants")]
    [InlineData("delete", PostgresErrorCodes.ForeignKeyViolation, ErrorCodes.Conflict, "assigned to one or more product variants")]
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

    // --- Missing ---

    [Theory]
    [InlineData("get")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task MissingAttributeReturnsNotFound(string method)
    {
        _repository.Setup(x => x.GetAsync(_red.Id, It.IsAny<CancellationToken>())).ReturnsAsync((VariantAttributeModel?)null);
        _repository.Setup(x => x.DeleteAsync(_red.Id, _version, It.IsAny<CancellationToken>())).ReturnsAsync((VariantAttributeModel?)null);

        AssertError(await RunAsync(method), ErrorCodes.NotFound, "could not be found");
        _repository.Verify(x => x.UpdateAsync(It.IsAny<VariantAttributeModel>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // --- Pages ---

    [Theory]
    [InlineData(1, 0)]  // There are no attributes at all
    [InlineData(99, 3)] // The page is past the end
    public async Task GetAllAsyncReturnsEmptyPage(int pageNumber, int totalCount)
    {
        SetupPage(new PagedResult<VariantAttributeModel>([], totalCount, pageNumber, 10, totalCount));

        ApiResponse<PagedResult<VariantAttributeDto>> response = await _service.GetAllAsync(Username, pageNumber, 10, CancellationToken.None);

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
        SetupPage(new PagedResult<VariantAttributeModel>([], 0, pageNumber, itemsPerPage, 0));

        AssertError(await _service.GetAllAsync(Username, pageNumber, itemsPerPage, CancellationToken.None), ErrorCodes.BadRequest, "1 or greater");
        _repository.Verify(x => x.GetAllAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // --- Helpers ---

    private Task<ApiResponse<VariantAttributeDto>> RunAsync(string method)
    {
        return method switch
        {
            "create" => _service.CreateAsync(Username, new CreateVariantAttributeDto("Size", "L"), CancellationToken.None),
            "get" => _service.GetAsync(Username, _red.Id, CancellationToken.None),
            "update" => UpdateAsync("Color", "Blue"),
            "delete" => _service.DeleteAsync(Username, _red.Id, _version, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };
    }

    private Task<ApiResponse<VariantAttributeDto>> UpdateAsync(string name, string value) =>
        _service.UpdateAsync(Username, _red.Id, _version, new UpdateVariantAttributeDto(name, value), CancellationToken.None);

    private void SetupException(string method, Exception exception)
    {
        switch (method)
        {
            case "create":
                _repository.Setup(x => x.AddAsync(It.IsAny<VariantAttributeModel>(), It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "get":
                _repository.Setup(x => x.GetAsync(_red.Id, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "update":
                _repository.Setup(x => x.UpdateAsync(_red, _version, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            case "delete":
                _repository.Setup(x => x.DeleteAsync(_red.Id, _version, It.IsAny<CancellationToken>())).ThrowsAsync(exception);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method));
        }
    }

    private void SetupPage(PagedResult<VariantAttributeModel> page) =>
        _repository.Setup(x => x.GetAllAsync(page.PageNumber, page.ItemsPerPage, It.IsAny<CancellationToken>())).ReturnsAsync(page);

    private static void AssertSuccess(ApiResponse<VariantAttributeDto> response, string name, string value)
    {
        Assert.Equal(ErrorCodes.None, response.Code);
        Assert.Null(response.Error);
        Assert.Equal((name, value), (response.Data?.Name, response.Data?.Value));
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