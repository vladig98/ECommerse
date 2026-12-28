namespace ECommerce.Catalog.Repositories;

public class CategoryRepository(
    MainDbContext dbContext, 
    ILogger logger) : ICategoryRepository
{
    private readonly ILogger _logger = logger.ForContext<CategoryRepository>();

    public async Task<Category> AddAsync(Category category, CancellationToken token)
    {
        _logger.Debug("Executing INSERT for new Category in database.");

        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync(token);

        // Pulls related entities
        Category? createdCategory = await GetAsync(category.Id, token);

        return createdCategory!;
    }

    public async Task<Category?> DeleteAsync(Guid id, Guid version, CancellationToken token)
    {
        Category? category = await GetAsync(id, token);
        if (category is null)
        {
            _logger.Debug("Category '{CategoryId}' not found during DELETE.", id);
            return category;
        }

        _logger.Debug("Executing DELETE for Category '{CategoryId}' in database.", id);

        dbContext.Entry(category).Property(p => p.Version).OriginalValue = version;
        dbContext.Categories.Remove(category);

        await dbContext.SaveChangesAsync(token);

        return category;
    }

    public async Task<PagedResult<Category>> GetAllAsync(int pageNumber = 1, int itemsPerPage = 100, CancellationToken token = default)
    {
        _logger.Debug("Executing COUNT and SELECT for paginated Categories.");

        int totalCount = await dbContext.Categories.CountAsync(token);
        int totalPages = (int)Math.Ceiling(totalCount / (double)itemsPerPage);

        int realPageNumber = Math.Clamp(pageNumber - 1, 0, totalPages);
        int itemsToSkip = realPageNumber * itemsPerPage;

        List<Category> items = await dbContext.Categories
            .GetAllRelatedEntities()
            .AsSplitQuery()
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Skip(itemsToSkip)
            .Take(itemsPerPage)
            .ToListAsync(token);

        return new PagedResult<Category>(items, totalCount, pageNumber, itemsPerPage, totalPages);
    }

    public async Task<Category?> GetAsync(Guid id, CancellationToken token)
    {
        _logger.Debug("Executing SELECT for Category '{CategoryId}'.", id);

        return await dbContext.Categories
                .GetAllRelatedEntities()
                .AsSplitQuery()
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken: token);
    }

    public async Task UpdateAsync(Category category, Guid version, CancellationToken token)
    {
        _logger.Debug("Executing UPDATE for Category '{CategoryId}' in database.", category.Id);

        dbContext.Entry(category).Property(p => p.Version).OriginalValue = version;
        await dbContext.SaveChangesAsync(token);
    }
}