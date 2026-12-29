using System.Security.Claims;

namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class HttpContextExtensionsTests
{
    [Theory]
    [InlineData("admin", "admin")]
    [InlineData("", "Anonymous")]
    [InlineData("  ", "Anonymous")]
    [InlineData(null, "Anonymous")]
    public void GetUsernameFallsBackToAnonymous(string? name, string expected)
    {
        List<Claim> claims = name is null ? [] : [new Claim(ClaimTypes.Name, name)];
        DefaultHttpContext context = new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };

        Assert.Equal(expected, context.GetUsername());
    }
}