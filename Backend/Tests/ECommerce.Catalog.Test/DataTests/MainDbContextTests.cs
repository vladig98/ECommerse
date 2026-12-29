namespace ECommerce.Catalog.Test.DataTests;

public sealed class MainDbContextTests : IDisposable
{
    private readonly MainDbContext mainDbContext;

    public MainDbContextTests()
    {
        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>()
           .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
           .Options;

        mainDbContext = new(options);
    }

    public void Dispose() => mainDbContext.Dispose();

    [Fact]
    public void TestEnsureDBHasCitextExtensionEnabled()
    {
        IReadOnlyList<PostgresExtension> extensions = mainDbContext.Model.GetPostgresExtensions();
        FieldInfo? field = typeof(PostgresExtension).GetField("_annotationName", BindingFlags.NonPublic | BindingFlags.Instance);

        bool hasCitext = extensions.Any(ext => field?.GetValue(ext) is string annotationName && annotationName.Contains("citext", StringComparison.Ordinal));
        Assert.True(hasCitext, "The 'citext' PostgreSQL extension is not configured.");
    }

    [Fact]
    public void TestEnsureEveryModelHasDedicatedEntityTypeConfiguration()
    {
        List<Type> modelTypes = [.. typeof(BaseModel).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(BaseModel).IsAssignableFrom(t))];

        List<Type> configurationInterfaces = [.. typeof(MainDbContext).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract)
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>))];

        HashSet<Type> configuredEntityTypes = [.. configurationInterfaces.Select(i => i.GenericTypeArguments[0])];

        foreach (Type modelType in modelTypes)
        {
            Assert.True(
                configuredEntityTypes.Contains(modelType),
                $"Domain model '{modelType.Name}' is missing a dedicated IEntityTypeConfiguration<{modelType.Name}> class."
            );
        }
    }

    [Fact]
    public void TestEnsureEveryConfigurationIsApplied()
    {
        IEnumerable<string> configurations = typeof(MainDbContext).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.GetInterfaces()
                .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)))
            .Select(t => t.Name)
            .Order(StringComparer.Ordinal);

        // OnModelCreating is protected, so it can only be called with our own builder through reflection
        RecordingModelBuilder builder = new();
        typeof(MainDbContext)
            .GetMethod("OnModelCreating", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(mainDbContext, [builder]);

        Assert.NotEmpty(builder.Applied);
        Assert.Equal(configurations, builder.Applied.Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    // Fails when a model or configuration changed and nobody added a migration for it
    [Fact]
    public void TestEnsureNoMigrationIsMissing()
    {
        // The in-memory provider has no migrations. Comparing the models never connects to the database
        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>()
            .UseNpgsql("Host=unused")
            .Options;

        using MainDbContext context = new(options);

        Assert.False(context.Database.HasPendingModelChanges(), "The model changed. Add a migration for it.");
    }

    [Fact]
    public void TestEnsureAllEntitiesHaveExplicitTableNames()
    {
        IEnumerable<IEntityType> entityTypes = mainDbContext.Model.GetEntityTypes();

        foreach (IEntityType entity in entityTypes)
        {
            string? tableName = entity.GetTableName();
            Assert.NotNull(tableName);
        }
    }

    [Fact]
    public void TestEnsureNoUnintendedShadowProperties()
    {
        IEnumerable<IProperty> shadowProperties = mainDbContext.Model.GetEntityTypes()
            .SelectMany(e => e.GetProperties())
            .Where(p => p.IsShadowProperty() && p.Name != "PeriodStart" && p.Name != "PeriodEnd");

        Assert.Empty(shadowProperties);
    }

    [Fact]
    public void TestEnsureOnlyBaseModelsAreInDBSets()
    {
        Type[] props = [.. mainDbContext.GetType().GetProperties()
            .Select(x => x.PropertyType)
            .Where(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(x => x.GenericTypeArguments[0])];

        foreach (Type dbSet in props)
        {
            Assert.True(typeof(BaseModel).IsAssignableFrom(dbSet));
        }
    }

    [Fact]
    public void TestEnsureDBSetsHaveNoSetters()
    {
        PropertyInfo[] dbSets = [.. typeof(MainDbContext).GetProperties()
            .Where(x => x.PropertyType.IsGenericType && x.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))];

        Assert.NotEmpty(dbSets);
        Assert.All(dbSets, x => Assert.False(x.CanWrite, $"'{x.Name}' should not have a setter."));
    }

    [Fact]
    public void TestEnsureAllBaseModelsAreInDBSets()
    {
        Type[] models = [.. typeof(BaseModel).Assembly.GetTypes()
            .Where(type => typeof(BaseModel).IsAssignableFrom(type) && !type.IsAbstract && type.IsClass)];

        HashSet<Type> types = [.. mainDbContext.Model.GetEntityTypes().Select(x => x.ClrType)];

        foreach (Type model in models)
        {
            Assert.Contains(model, types);
        }
    }

    // EF doesn't remember which configurations it applied, so write them down as they come in
    private sealed class RecordingModelBuilder : ModelBuilder
    {
        public List<Type> Applied { get; } = [];

        public override ModelBuilder ApplyConfiguration<TEntity>(IEntityTypeConfiguration<TEntity> configuration)
        {
            Applied.Add(configuration.GetType());
            return this;
        }
    }
}