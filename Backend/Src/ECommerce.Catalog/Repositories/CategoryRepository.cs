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

    public async Task<(Category? Category, bool IsInUse)> DeleteAsync(Guid id, Guid version, CancellationToken token)
    {
        Category? category = await GetAsync(id, token);
        if (category is null)
        {
            _logger.Debug("Category '{CategoryId}' not found during DELETE.", id);
            return (category, false);
        }

        if (await dbContext.Categories.AnyAsync(x => x.ParentCategoryId == id, token) ||
            await dbContext.Products.AnyAsync(x => x.CategoryId == id, token))
        {
            _logger.Debug("Category '{CategoryId}' still has subcategories or products, skipping DELETE.", id);
            return (null, true);
        }

        _logger.Debug("Executing DELETE for Category '{CategoryId}' in database.", id);

        dbContext.Entry(category).Property(p => p.Version).OriginalValue = version;
        dbContext.Categories.Remove(category);

        await dbContext.SaveChangesAsync(token);

        return (category, false);
    }

    public async Task<PagedResult<Category>> GetAllAsync(int pageNumber = 1, int itemsPerPage = 100, CancellationToken token = default)
    {
        _logger.Debug("Executing SELECT for all Categories to build a page.");

        // Include only goes one level deep, so load every category and link them in memory
        List<Category> categories = await dbContext.Categories
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(token);

        LinkCategories(categories);

        int totalCount = categories.Count;
        int totalPages = (int)Math.Ceiling(totalCount / (double)itemsPerPage);

        int realPageNumber = Math.Clamp(pageNumber - 1, 0, totalPages);
        int itemsToSkip = realPageNumber * itemsPerPage;

        List<Category> items = [.. categories.Skip(itemsToSkip).Take(itemsPerPage)];

        return new PagedResult<Category>(items, totalCount, pageNumber, itemsPerPage, totalPages);
    }

    public async Task<Category?> GetAsync(Guid id, CancellationToken token)
    {
        _logger.Debug("Executing SELECT for Category '{CategoryId}'.", id);

        // Tracking every category lets EF link all the ancestors and descendants
        await dbContext.Categories.LoadAsync(token);

        return await dbContext.Categories.FindAsync([id], token);
    }

    public async Task<Category> UpdateAsync(Category category, Guid version, CancellationToken token)
    {
        _logger.Debug("Executing UPDATE for Category '{CategoryId}' in database.", category.Id);

        dbContext.Entry(category).Property(p => p.Version).OriginalValue = version;
        await dbContext.SaveChangesAsync(token);

        // Pulls related entities
        Category? updatedCategory = await GetAsync(category.Id, token);

        return updatedCategory!;
    }

    public async Task<bool> WouldCreateCycleAsync(Guid categoryId, Guid? newParentId, CancellationToken token)
    {
        _logger.Debug("Checking the ancestors of '{ParentCategoryId}' for Category '{CategoryId}'.", newParentId, categoryId);

        // Stops the walk if the stored data already contains a cycle
        HashSet<Guid> visited = [];
        Guid? currentId = newParentId;

        while (currentId is Guid id)
        {
            if (id == categoryId || !visited.Add(id))
            {
                return true;
            }

            currentId = await dbContext.Categories
                .Where(x => x.Id == id)
                .Select(x => x.ParentCategoryId)
                .FirstOrDefaultAsync(token);
        }

        return false;
    }

    private static void LinkCategories(List<Category> categories)
    {
        Dictionary<Guid, Category> categoriesById = categories.ToDictionary(x => x.Id);

        foreach (Category category in categories)
        {
            if (category.ParentCategoryId is Guid parentId &&
                categoriesById.TryGetValue(parentId, out Category? parent))
            {
                category.ParentCategory = parent;
                parent.SubCategories.Add(category);
            }
        }
    }
}