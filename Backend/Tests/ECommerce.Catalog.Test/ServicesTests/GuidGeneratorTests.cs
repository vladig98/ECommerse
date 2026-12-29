namespace ECommerce.Catalog.Test.ServicesTests;

public sealed class GuidGeneratorTests
{
    private readonly GuidGenerator _generator = new();

    [Fact]
    public void NewV4ReturnsVersion4() => Assert.Equal(4, _generator.NewV4().Version);

    [Fact]
    public void NewV7ReturnsVersion7() => Assert.Equal(7, _generator.NewV7().Version);

    [Fact]
    public void EveryValueIsDifferent()
    {
        Guid[] values = [.. Enumerable.Range(0, 1000).SelectMany(_ => new[] { _generator.NewV4(), _generator.NewV7() })];

        Assert.Distinct(values);
    }

    // New rows go to the end of the index because of this.
    // Values from the same millisecond can be in any order, so wait for the next one
    [Fact]
    public async Task NewV7SortsAfterOlderValues()
    {
        Guid older = _generator.NewV7();
        await Task.Delay(50, CancellationToken.None);
        Guid newer = _generator.NewV7();

        Assert.True(newer > older);
    }

    [Fact]
    public void NewV7StartsWithCurrentTime()
    {
        long before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Guid value = _generator.NewV7();
        long after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        // The first 48 bits, which are 12 hexadecimal digits, are the time in milliseconds
        long timestamp = Convert.ToInt64(value.ToString("N")[..12], 16);

        Assert.InRange(timestamp, before, after);
    }
}