namespace ECommerce.Catalog.Services;

public class PageChecker(
    MainDbContext dbContext,
    ILogger logger) : IPageChecker
{
    private readonly ILogger _logger = logger.ForContext<PageChecker>();

    /// <inheritdoc />
    public async Task<bool> ExistsAsync<T>(int pageNumber, int pageSize, CancellationToken token) where T : BaseModel
    {
        // Most requests are for the first page, so they don't need the extra query
        if (pageNumber == 1)
        {
            return true;
        }

        try
        {
            int totalCount = await dbContext.Set<T>().CountAsync(token);

            // As long, because a high page number times the page size doesn't fit in an int
            return (pageNumber - 1L) * pageSize < totalCount;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The page can still be in the cache. If it isn't, the service returns the error
            _logger.Warning(ex, "Failed to check whether page {PageNumber} of '{EntityType}' exists", pageNumber, typeof(T).Name);
            return true;
        }
    }
}