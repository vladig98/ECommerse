namespace ECommerce.Catalog.Test.ServicesTests;

// The same rules hold for all three cached services, so each test here runs once per service.
// HybridCache is the real one. It keeps values in the memory of the app and in Redis, which FakeRedis replaces
public abstract class CachedServiceTests<TCachedService, TDto> where TDto : class
{
    protected const string Username = "testuser";

    private readonly FakeRedis _redis = new();
    private readonly TestLogger<TCachedService> _logger = new();

    protected CachedServiceTests() => StartApp();

    protected static Guid Id { get; } = Guid.NewGuid();
    protected static Guid Version { get; } = Guid.NewGuid();

    // The mocked service behind the cache, which reads from the database in the real app
    protected abstract Mock Service { get; }
    protected abstract string ItemKey { get; }

    protected abstract void CreateCachedService(HybridCache cache, ILogger<TCachedService> logger);
    protected abstract TDto CreateItem(string name);

    // Every method of the mocked service returns this response
    protected abstract void SetupItem(ApiResponse<TDto> response);
    protected abstract void SetupGet(Task<ApiResponse<TDto>> response);
    protected abstract void SetupPage(int pageNumber, int itemsPerPage, ApiResponse<PagedResult<TDto>> response);

    protected abstract Task<ApiResponse<TDto>> GetAsync();
    protected abstract Task<ApiResponse<PagedResult<TDto>>> GetAllAsync(int pageNumber, int itemsPerPage);
    protected abstract Task<ApiResponse<TDto>> CreateAsync();
    protected abstract Task<ApiResponse<TDto>> UpdateAsync();
    protected abstract Task<ApiResponse<TDto>> DeleteAsync();

    // --- Reading ---

    [Fact]
    public async Task GetAsyncReturnsItemFromServiceWhenNotCached()
    {
        SetupItem("Item");

        AssertItem("Item", await GetAsync());
        AssertServiceCalls(1);
    }

    // After a restart the memory is empty, so the value has to come from Redis
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAsyncReturnsCachedItem(bool isRestarted)
    {
        SetupItem("Item");
        await GetAsync();
        await RestartAppAsync(isRestarted, ItemKey);

        AssertItem("Item", await GetAsync());
        AssertServiceCalls(1);
    }

    [Fact]
    public async Task GetAllAsyncReturnsPageFromServiceWhenNotCached()
    {
        SetupPage("Item");

        AssertPage("Item", await GetAllAsync(1, 10));
        AssertServiceCalls(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAllAsyncReturnsCachedPage(bool isRestarted)
    {
        SetupPage("Item");
        await GetAllAsync(1, 10);
        await RestartAppAsync(isRestarted, "_P1_S10");

        AssertPage("Item", await GetAllAsync(1, 10));
        AssertServiceCalls(1);
    }

    [Theory]
    [InlineData(2, 10)]
    [InlineData(1, 20)]
    public async Task GetAllAsyncCachesEachPageSeparately(int pageNumber, int itemsPerPage)
    {
        SetupPage("Item");
        SetupPage(pageNumber, itemsPerPage, CreatePage("Other page"));
        await GetAllAsync(1, 10);

        AssertPage("Other page", await GetAllAsync(pageNumber, itemsPerPage));
    }

    // Without this, every request would go to the database when a popular item expires
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SimultaneousRequestsAskServiceOnce(bool isFound)
    {
        ApiResponse<TDto> response = isFound ? ApiResponse<TDto>.Success(CreateItem("Item")) : ApiResponse<TDto>.NotFound("Not found");
        TaskCompletionSource<ApiResponse<TDto>> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        SetupGet(pending.Task);

        Task<ApiResponse<TDto>>[] requests = [GetAsync(), GetAsync(), GetAsync()];
        pending.SetResult(response);

        Assert.All(await Task.WhenAll(requests), x => Assert.Equal((response.Code, response.Error), (x.Code, x.Error)));
        AssertServiceCalls(1);
    }

    // --- Errors from the service ---

    // The next request has to ask again, because the item can exist by then
    [Fact]
    public async Task GetAsyncReturnsErrorWithoutCachingIt()
    {
        SetupItem(ApiResponse<TDto>.NotFound("Not found"));
        AssertError(await GetAsync(), ErrorCodes.NotFound, "Not found");

        SetupItem("Item");
        AssertItem("Item", await GetAsync());
    }

    [Fact]
    public async Task GetAllAsyncReturnsErrorWithoutCachingIt()
    {
        SetupPage(1, 10, ApiResponse<PagedResult<TDto>>.Failure("Database is down"));
        AssertError(await GetAllAsync(1, 10), ErrorCodes.Generic, "Database is down");

        SetupPage("Item");
        AssertPage("Item", await GetAllAsync(1, 10));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    public async Task GetAllAsyncDoesNotCacheInvalidPages(int pageNumber, int itemsPerPage)
    {
        SetupPage(pageNumber, itemsPerPage, ApiResponse<PagedResult<TDto>>.BadRequest("Invalid page"));

        AssertError(await GetAllAsync(pageNumber, itemsPerPage), ErrorCodes.BadRequest, "Invalid page");
        AssertError(await GetAllAsync(pageNumber, itemsPerPage), ErrorCodes.BadRequest, "Invalid page");

        AssertServiceCalls(2);
        Assert.DoesNotContain(_redis.Keys, x => x.Contains("_P", StringComparison.Ordinal));
    }

    // --- Writing ---

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsyncCachesItemAndClearsPages(bool isRestarted)
    {
        SetupPage("Old page");
        await GetAllAsync(1, 10);

        SetupItem("New item");
        AssertItem("New item", await CreateAsync());
        await RestartAppAsync(isRestarted, ItemKey);

        await AssertOnlyItemIsCachedAsync("New item");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsyncReplacesCachedItemAndClearsPages(bool isRestarted)
    {
        await CacheOldValuesAsync();

        SetupItem("New item");
        AssertItem("New item", await UpdateAsync());
        await RestartAppAsync(isRestarted, ItemKey);

        await AssertOnlyItemIsCachedAsync("New item");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteAsyncClearsItemAndPages(bool isRestarted)
    {
        await CacheOldValuesAsync();

        AssertItem("Old item", await DeleteAsync());
        await RestartAppAsync(isRestarted);

        await AssertNothingOldIsCachedAsync();
    }

    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task FailedWriteLeavesCacheAlone(string method)
    {
        await CacheOldValuesAsync();
        SetupItem(ApiResponse<TDto>.VersionMismatch("Changed by someone else"));
        SetupPage("New page");

        AssertError(await WriteAsync(method), ErrorCodes.VersionMismatch, "Changed by someone else");

        AssertItem("Old item", await GetAsync());
        AssertPage("Old page", await GetAllAsync(1, 10));
    }

    // --- Redis is down ---

    [Fact]
    public async Task ReadsComeFromServiceWhenRedisIsDown()
    {
        _redis.IsDown = true;
        SetupItem("Item");
        SetupPage("Item");

        AssertItem("Item", await GetAsync());
        AssertPage("Item", await GetAllAsync(1, 10));
    }

    // The memory of the app still works without Redis, so it must not keep the old values
    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task WritesSucceedAndClearMemoryWhenRedisIsDown(string method)
    {
        await CacheOldValuesAsync();
        _redis.IsDown = true;

        SetupItem("New item");
        AssertItem("New item", await WriteAsync(method));

        Assert.Contains(_logger.Entries, x => x.Level == LogLevel.Warning);
        await AssertNothingOldIsCachedAsync();
    }

    // --- Setup ---

    protected void SetupItem(string name) => SetupItem(ApiResponse<TDto>.Success(CreateItem(name)));

    private void SetupPage(string name) => SetupPage(1, 10, CreatePage(name));

    private ApiResponse<PagedResult<TDto>> CreatePage(string name) =>
        ApiResponse<PagedResult<TDto>>.Success(new PagedResult<TDto>([CreateItem(name)], 1, 1, 10, 1));

    private async Task CacheOldValuesAsync()
    {
        SetupItem("Old item");
        SetupPage("Old page");
        await GetAsync();
        await GetAllAsync(1, 10);
        await _redis.WaitForAsync(ItemKey);
        await _redis.WaitForAsync("_P1_S10");
    }

    private Task<ApiResponse<TDto>> WriteAsync(string method)
    {
        return method switch
        {
            "create" => CreateAsync(),
            "update" => UpdateAsync(),
            "delete" => DeleteAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };
    }

    // HybridCache writes to Redis after it returns the value, so wait for that first
    private async Task RestartAppAsync(bool isRestarted, string? expectedKey = null)
    {
        if (!isRestarted)
        {
            return;
        }

        if (expectedKey is not null)
        {
            await _redis.WaitForAsync(expectedKey);
        }

        StartApp();
    }

    private void StartApp()
    {
        ServiceCollection services = new();
        services.AddSingleton<IDistributedCache>(_redis);
        services.AddHybridCache();

        CreateCachedService(services.BuildServiceProvider().GetRequiredService<HybridCache>(), _logger);
    }

    // --- Asserts ---

    private async Task AssertOnlyItemIsCachedAsync(string name)
    {
        SetupItem("Not cached");
        SetupPage("Not cached");

        AssertItem(name, await GetAsync());
        AssertPage("Not cached", await GetAllAsync(1, 10));
    }

    private async Task AssertNothingOldIsCachedAsync()
    {
        SetupItem("New item");
        SetupPage("New page");

        AssertItem("New item", await GetAsync());
        AssertPage("New page", await GetAllAsync(1, 10));
    }

    protected void AssertServiceCalls(int expected) => Assert.Equal(expected, Service.Invocations.Count);

    protected void AssertItem(string name, ApiResponse<TDto> response)
    {
        Assert.Equal(ErrorCodes.None, response.Code);
        AssertSame(CreateItem(name), response.Data);
    }

    private void AssertPage(string name, ApiResponse<PagedResult<TDto>> response)
    {
        Assert.Equal(ErrorCodes.None, response.Code);
        AssertSame(CreateItem(name), Assert.Single(response.Data!.Items));
    }

    private static void AssertError<T>(ApiResponse<T> response, ErrorCodes code, string error)
    {
        Assert.Equal((code, error), (response.Code, response.Error));
        Assert.Null(response.Data);
    }

    // Compares every value, so a property that gets lost on the way through the cache fails too
    private static void AssertSame(TDto expected, TDto? actual) =>
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
}