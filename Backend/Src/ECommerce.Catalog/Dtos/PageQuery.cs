using System.Runtime.CompilerServices;

namespace ECommerce.Catalog.Dtos;

/// <summary>
/// The page of <typeparamref name="T"/> that a request asks for.
/// </summary>
public sealed record class PageQuery<T>
(
    [FromQuery(Name = "pageNumber")]
    [Description(ApiDocs.PageNumber)]
    [Range(1, int.MaxValue)]
    int PageNumber = 1,

    [FromQuery(Name = "pageSize")]
    [Description(ApiDocs.PageSize)]
    [Range(1, Constants.PageMaxSize)]
    int PageSize = 100
) : IAsyncValidatableObject where T : BaseModel
{
    // Runs only when the ranges above are valid
    public async IAsyncEnumerable<ValidationResult> ValidateAsync(
        ValidationContext validationContext, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IPageChecker pageChecker = validationContext.GetRequiredService<IPageChecker>();

        if (!await pageChecker.ExistsAsync<T>(PageNumber, PageSize, cancellationToken))
        {
            yield return new ValidationResult($"Page {PageNumber} does not exist.", [nameof(PageNumber)]);
        }
    }

    // The interface also requires a version that isn't async, but that one can't call the database without blocking
    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext) =>
        throw new NotSupportedException($"Use {nameof(ValidateAsync)}.");
}