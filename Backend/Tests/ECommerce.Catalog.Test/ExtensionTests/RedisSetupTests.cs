using Microsoft.AspNetCore.Builder;
using System.Diagnostics;

namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class RedisSetupTests
{
    // Uses the real Redis client with nothing to connect to. The default settings need over 10 seconds for these reads
    [Fact]
    public async Task ReadsDoNotWaitForRedisWhenItIsDown()
    {
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Configuration["ConnectionStrings:Redis"] = "127.0.0.1:1";
        builder.AddCache();

        await using ServiceProvider provider = builder.Services.BuildServiceProvider();
        HybridCache cache = provider.GetRequiredService<HybridCache>();

        Stopwatch stopwatch = Stopwatch.StartNew();
        string first = await cache.GetOrCreateAsync("first", _ => ValueTask.FromResult("from the database"), cancellationToken: CancellationToken.None);
        string second = await cache.GetOrCreateAsync("second", _ => ValueTask.FromResult("from the database"), cancellationToken: CancellationToken.None);

        Assert.Equal(["from the database", "from the database"], [first, second]);
        Assert.InRange(stopwatch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(4));
    }

    [Fact]
    public async Task EmptyConnectionStringUsesOnlyMemory()
    {
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Configuration["ConnectionStrings:Redis"] = "";
        builder.AddCache();

        await using ServiceProvider provider = builder.Services.BuildServiceProvider();

        Assert.Null(provider.GetService<IDistributedCache>());
        Assert.NotNull(provider.GetService<HybridCache>());
    }

    [Fact]
    public void AddCacheFailsWithoutConnectionString()
    {
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        Assert.Throws<InvalidOperationException>(() => builder.AddCache());
    }
}