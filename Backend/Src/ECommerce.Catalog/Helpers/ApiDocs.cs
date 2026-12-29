namespace ECommerce.Catalog.Helpers;

/// <summary>
/// OpenAPI texts shared by several endpoints.
/// </summary>
public static class ApiDocs
{
    public const string PageNumber = "The page to return, starting at 1.";

    public const string PageSize = "The number of items per page, from 1 to 1000.";

    public const string InvalidPage =
        "`pageNumber` is less than 1 or past the last page, `pageSize` is not between 1 and 1000, or one of them is not a whole number.";

    public const string IfMatch =
        "The version you last read, taken from the resource's `version` field. Send the plain GUID, without quotes.";

    public const string InvalidId = "The ID is not a valid GUID.";

    public const string InvalidBody = "The request body is missing or is not valid JSON for this operation.";

    public const string InvalidUpdate =
        "The ID is not a valid GUID, the `If-Match` header is missing or is not a plain GUID, or the request body is missing or invalid.";

    public const string InvalidDelete =
        "The ID is not a valid GUID, or the `If-Match` header is missing or is not a plain GUID.";

    public const string DuplicateProduct = "The slug, a SKU or a GTIN is already in use.";

    public const string DuplicateCategory = "The slug is already in use.";

    public const string DuplicateAttribute = "An attribute with this name and value already exists.";

    public const string VersionMismatch =
        "The version in `If-Match` is out of date because someone else changed the resource. Get it again, then retry with the new version.";

    public const string ServerError = "An unexpected error occurred. The body contains a short message.";
}
