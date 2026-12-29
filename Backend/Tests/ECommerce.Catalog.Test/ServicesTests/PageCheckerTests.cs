namespace ECommerce.Catalog.Test.ServicesTests;

[Collection<PostgresCollection>]
public sealed class PageCheckerTests(PostgresFixture postgres)
{
    private readonly Mock<ILogger> _logger = new() { DefaultValue = DefaultValue.Mock };

    [Theory]
    [InlineData(1, 10, true)]
    [InlineData(2, 10, true)]
    [InlineData(3, 10, true)]                         // Has only the last 5 of the 25 categories
    [InlineData(4, 10, false)]
    [InlineData(5, 5, true)]                          // Exactly full, so there is no page 6
    [InlineData(6, 5, false)]
    [InlineData(2, 1000, false)]
    [InlineData(int.MaxValue, 1000, false)]
    public async Task PageExistsUntilItemsRunOut(int pageNumber, int pageSize, bool exists)
    {
        await using MainDbContext dbContext = await postgres.CreateEmptyDatabaseAsync();
        dbContext.AddRange(Enumerable.Range(1, 25).Select(x => new Category { Name = $"Category {x}", Slug = $"category-{x}" }));
        await dbContext.SaveChangesAsync(CancellationToken.None);

        Assert.Equal(exists, await new PageChecker(dbContext, _logger.Object).ExistsAsync<Category>(pageNumber, pageSize, CancellationToken.None));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task OnlyFirstPageExistsWithoutItems(int pageNumber, bool exists)
    {
        await using MainDbContext dbContext = await postgres.CreateEmptyDatabaseAsync();

        Assert.Equal(exists, await new PageChecker(dbContext, _logger.Object).ExistsAsync<Product>(pageNumber, 10, CancellationToken.None));
    }

    // Otherwise pages that are still in the cache would fail too
    [Fact]
    public async Task PageIsAcceptedWhenDatabaseIsDown()
    {
        await using MainDbContext dbContext = new(new DbContextOptionsBuilder<MainDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Timeout=1").Options);

        Assert.True(await new PageChecker(dbContext, _logger.Object).ExistsAsync<Product>(99, 10, CancellationToken.None));
    }
}