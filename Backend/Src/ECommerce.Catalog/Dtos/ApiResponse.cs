namespace ECommerce.Catalog.Dtos;

public sealed record class ApiResponse<T>
(
    string? Error = null,
    T? Data = default,
    ErrorCodes Code = ErrorCodes.None
);