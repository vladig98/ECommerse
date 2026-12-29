namespace ECommerce.Catalog.Test.ServicesTests;

// Runs on a real database, because only the database can decide which of two updates comes first
[Collection<PostgresCollection>]
public sealed class ProductServiceConcurrencyTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly Category _category = new() { Name = "Laptops", Slug = "laptops" };

    private Product _laptop = null!;

    public async ValueTask InitializeAsync()
    {
        _laptop = new CreateProductDto("Laptop", "laptop", null, null, true, _category.Id, [], [new("SKU-1", 10, null, [], [])]).ToModel();

        await using MainDbContext dbContext = await postgres.CreateEmptyDatabaseAsync();
        dbContext.AddRange(_category, _laptop);
        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // The first user changes the title and the price. The second one does the same, or only touches the variants
    [Theory]
    [InlineData("change the same")]
    [InlineData("change variant")]
    [InlineData("remove variant")]
    public async Task OnlyOneOfTwoSimultaneousUpdatesIsSaved(string secondChange)
    {
        ProductVariant variant = _laptop.Variants.Single();
        UpdateProductVariantDto variantDto = new(variant.Id, variant.Sku, variant.BasePrice, null, [], []);
        UpdateProductDto dto = new("Laptop", "laptop", null, null, true, _category.Id, [], [variantDto]);

        UpdateProductDto first = dto with { Title = "First", ProductVariants = [variantDto with { BasePrice = 11 }] };
        UpdateProductDto second = secondChange switch
        {
            "change the same" => dto with { Title = "Second", ProductVariants = [variantDto with { BasePrice = 22 }] },
            "change variant" => dto with { ProductVariants = [variantDto with { BasePrice = 22 }] },
            "remove variant" => dto with { ProductVariants = [] },
            _ => throw new ArgumentOutOfRangeException(nameof(secondChange))
        };

        ApiResponse<ProductDto>[] responses = await UpdateAtTheSameTimeAsync(first, second);

        // Either user can win, but never both
        ApiResponse<ProductDto> winner = Assert.Single(responses, x => x.Code == ErrorCodes.None);
        Assert.Single(responses, x => x.Code == ErrorCodes.VersionMismatch);

        // Everything comes from the winner. Nothing is mixed
        UpdateProductDto expected = winner == responses[0] ? first : second;
        await using MainDbContext dbContext = postgres.CreateContext();
        ProductDto stored = (await CreateRepository(dbContext).GetAsync(_laptop.Id, CancellationToken.None))!.ToDto();

        Assert.Equal(expected.Title, stored.Title);
        Assert.Equal(expected.ProductVariants.Select(x => x.BasePrice), stored.Variants.Select(x => x.BasePrice));
        Assert.Equal(winner.Data!.Version, stored.Version);
    }

    // Both updates send the same version, and neither one saves until both have loaded the product.
    // Without that wait, one would often finish before the other starts
    private async Task<ApiResponse<ProductDto>[]> UpdateAtTheSameTimeAsync(params UpdateProductDto[] updates)
    {
        int stillLoading = updates.Length;
        TaskCompletionSource everyoneLoaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

        return await Task.WhenAll(updates.Select(UpdateAsync));

        async Task<ApiResponse<ProductDto>> UpdateAsync(UpdateProductDto dto)
        {
            await using MainDbContext dbContext = postgres.CreateContext();
            ProductsRepository realRepository = CreateRepository(dbContext);

            Mock<IProductsRepository> repository = new();
            repository.Setup(x => x.GetAsync(_laptop.Id, It.IsAny<CancellationToken>()))
                .Returns(async (Guid id, CancellationToken token) =>
                {
                    Product? product = await realRepository.GetAsync(id, token);

                    if (Interlocked.Decrement(ref stillLoading) == 0)
                    {
                        everyoneLoaded.SetResult();
                    }

                    await everyoneLoaded.Task.WaitAsync(TimeSpan.FromSeconds(30), token);

                    return product;
                });
            repository.Setup(x => x.UpdateAsync(It.IsAny<Product>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Returns((Product product, Guid version, CancellationToken token) => realRepository.UpdateAsync(product, version, token));

            ProductService service = new(repository.Object, CreateLogger<ProductService>());

            return await service.UpdateAsync("testuser", _laptop.Id, _laptop.Version, dto, CancellationToken.None);
        }
    }

    private static ProductsRepository CreateRepository(MainDbContext dbContext) => new(dbContext, CreateLogger<ProductsRepository>());

    private static ILogger CreateLogger<T>()
    {
        Mock<ILogger> logger = new();
        logger.Setup(x => x.ForContext<T>()).Returns(logger.Object);

        return logger.Object;
    }
}