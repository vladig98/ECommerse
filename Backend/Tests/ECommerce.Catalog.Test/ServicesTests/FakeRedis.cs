using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ECommerce.Catalog.Test.ServicesTests;

// Keeps values in memory, and can go down like the real Redis.
// HybridCache ignores a plain MemoryDistributedCache, because it already has a memory cache of its own
internal sealed class FakeRedis : IDistributedCache
{
    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly ConcurrentDictionary<string, bool> _keys = [];

    public bool IsDown { get; set; }

    public IEnumerable<string> Keys => _keys.Keys;

    public async Task WaitForAsync(string keyPart)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));

        while (!Keys.Any(x => x.Contains(keyPart, StringComparison.Ordinal)))
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        await FailWhenDownAsync();

        return await _cache.GetAsync(key, token);
    }

    public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        await FailWhenDownAsync();
        await _cache.SetAsync(key, value, options, token);
        _keys[key] = true;
    }

    public async Task RemoveAsync(string key, CancellationToken token = default)
    {
        await FailWhenDownAsync();
        await _cache.RemoveAsync(key, token);
        _keys.TryRemove(key, out _);
    }

    public async Task RefreshAsync(string key, CancellationToken token = default)
    {
        await FailWhenDownAsync();
        await _cache.RefreshAsync(key, token);
    }

    public byte[]? Get(string key) => throw new NotSupportedException("Use the async methods");

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw new NotSupportedException("Use the async methods");

    public void Remove(string key) => throw new NotSupportedException("Use the async methods");

    public void Refresh(string key) => throw new NotSupportedException("Use the async methods");

    private async Task FailWhenDownAsync()
    {
        await Task.Yield();

        if (IsDown)
        {
            throw new TimeoutException("Redis is down");
        }
    }
}