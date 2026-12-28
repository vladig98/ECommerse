namespace ECommerce.Catalog.Exceptions;

public class CacheFactoryException<T>(ApiResponse<T> response) : Exception
{
    public ApiResponse<T> ApiResponse { get; } = response;
}
