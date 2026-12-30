namespace ECommerce.Catalog.Test;

// Test classes in this collection share one container and run one after another
[CollectionDefinition]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;

// Starts a real PostgreSQL in Docker and creates the schema from the migrations.
// The in-memory provider ignores unique indexes, foreign keys and check constraints
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18.3").Build();

    public MainDbContext CreateContext()
    {
        // The interceptor gives every saved entity a new version, like in the real app
        return new MainDbContext(new DbContextOptionsBuilder<MainDbContext>()
            .UseNpgsql(_container.GetConnectionString())
            .AddInterceptors(new AuditInterceptor(TimeProvider.System, new GuidGenerator()))
            .Options);
    }

    public async Task<MainDbContext> CreateEmptyDatabaseAsync()
    {
        MainDbContext dbContext = CreateContext();

        // CASCADE also empties the products, variants and media
        await dbContext.Database.ExecuteSqlRawAsync("""TRUNCATE "Categories", "VariantAttributes", "EventMessages", "DeadLetterMessages", "ProcessedEvents" CASCADE""", CancellationToken.None);

        return dbContext;
    }

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        await using MainDbContext dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public static async Task AssertRejectedAsync(string constraint, Func<Task> action)
    {
        DbUpdateException exception = await Assert.ThrowsAsync<DbUpdateException>(action);

        Assert.Equal(constraint, Assert.IsType<Npgsql.PostgresException>(exception.InnerException).ConstraintName);
    }
}