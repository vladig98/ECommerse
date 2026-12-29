namespace ECommerce.Catalog.Repositories;

public class ProductsRepository(
    MainDbContext dbContext, 
    ILogger logger) : IProductsRepository
{
    private readonly ILogger _logger = logger.ForContext<ProductsRepository>();

    public async Task<Product> AddAsync(Product product, CancellationToken token)
    {
        _logger.Debug("Executing INSERT for new Product in database.");

        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync(token);

        // Pulls related entities
        Product? createdProduct = await GetAsync(product.Id, token);

        return createdProduct!;
    }

    public async Task<Product?> DeleteAsync(Guid id, Guid version, CancellationToken token)
    {
        Product? product = await GetAsync(id, token);
        if (product is null)
        {
            _logger.Debug("Product '{ProductId}' not found during DELETE.", id);
            return product;
        }

        _logger.Debug("Executing DELETE for Product '{ProductId}' in database.", id);

        dbContext.Entry(product).Property(p => p.Version).OriginalValue = version;
        dbContext.Products.Remove(product);

        await dbContext.SaveChangesAsync(token);

        return product;
    }

    public async Task<PagedResult<Product>> GetAllAsync(int pageNumber = 1, int itemsPerPage = 100, CancellationToken token = default)
    {
        _logger.Debug("Executing COUNT and SELECT for paginated Products.");

        int totalCount = await dbContext.Products.CountAsync(token);
        int totalPages = (int)Math.Ceiling(totalCount / (double)itemsPerPage);

        int realPageNumber = Math.Clamp(pageNumber - 1, 0, totalPages);
        int itemsToSkip = realPageNumber * itemsPerPage;

        List<Product> items = await dbContext.Products
            .GetAllRelatedEntities()
            .AsSplitQuery()
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Skip(itemsToSkip)
            .Take(itemsPerPage)
            .ToListAsync(token);

        return new PagedResult<Product>(items, totalCount, pageNumber, itemsPerPage, totalPages);
    }

    public async Task<Product?> GetAsync(Guid id, CancellationToken token)
    {
        _logger.Debug("Executing SELECT for Product '{ProductId}'.", id);

        return await dbContext.Products
                .GetAllRelatedEntities()
                .AsSplitQuery()
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken: token);
    }

    public async Task<Product> UpdateAsync(Product product, Guid version, CancellationToken token)
    {
        _logger.Debug("Executing UPDATE for Product '{ProductId}' in database.", product.Id);

        dbContext.Entry(product).State = EntityState.Modified;
        dbContext.Entry(product).Property(p => p.Version).OriginalValue = version;

        await dbContext.SaveChangesAsync(token);

        // Pulls related entities. Without the clear, EF would also link the previous category if it is still tracked
        dbContext.ChangeTracker.Clear();
        Product? updatedProduct = await GetAsync(product.Id, token);

        return updatedProduct!;
    }
}