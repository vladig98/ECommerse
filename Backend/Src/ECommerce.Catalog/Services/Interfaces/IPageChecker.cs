namespace ECommerce.Catalog.Services.Interfaces;

/// <summary>
/// Checks whether a page exists before it is loaded.
/// </summary>
public interface IPageChecker
{
    /// <summary>
    /// Checks whether there are enough entities of type <typeparamref name="T"/> to reach the page.
    /// </summary>
    /// <remarks>
    /// The first page always exists, even when there are no entities at all.
    /// </remarks>
    /// <returns><see langword="false"/> when the page is past the end.</returns>
    Task<bool> ExistsAsync<T>(int pageNumber, int pageSize, CancellationToken token) where T : BaseModel;
}