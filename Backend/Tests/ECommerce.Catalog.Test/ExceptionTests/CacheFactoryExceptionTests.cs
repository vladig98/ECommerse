using ECommerce.Catalog.Exceptions;

namespace ECommerce.Catalog.Test.ExceptionTests;

public sealed class CacheFactoryExceptionTests
{
    [Fact]
    public void KeepsTheResponseItWasCreatedWith()
    {
        ApiResponse<string> response = ApiResponse<string>.NotFound("Category missing");

        CacheFactoryException<string> exception = new(response);

        Assert.Same(response, exception.ApiResponse);
    }

    [Fact]
    public void ResponseCanOnlyBeSetByTheConstructor()
    {
        PropertyInfo property = typeof(CacheFactoryException<string>).GetProperty(nameof(CacheFactoryException<>.ApiResponse))!;

        Assert.Equal(typeof(ApiResponse<string>), property.PropertyType);

        // CanWrite is also true for init and private setters
        Assert.False(property.CanWrite, "ApiResponse should not have a setter.");
    }
}