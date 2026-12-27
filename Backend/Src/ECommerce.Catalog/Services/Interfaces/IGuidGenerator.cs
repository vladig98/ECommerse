namespace ECommerce.Catalog.Services.Interfaces;

/// <summary>
/// Generates GUIDs, so that tests can use predictable values.
/// </summary>
public interface IGuidGenerator
{
    /// <summary>
    /// Generates a random (version 4) GUID.
    /// </summary>
    /// <remarks>
    /// Values have no order. Suitable where only uniqueness matters, such as concurrency tokens.
    /// </remarks>
    /// <returns>A new version 4 GUID.</returns>
    Guid NewV4();

    /// <summary>
    /// Generates a time-ordered (version 7) GUID.
    /// </summary>
    /// <remarks>
    /// Starts with a millisecond timestamp, so new values sort after older ones. This suits
    /// primary keys, because new rows go to the end of the index. The creation time can be
    /// read from the value, so do not use it where that must stay private.
    /// </remarks>
    /// <returns>A new version 7 GUID.</returns>
    Guid NewV7();
}
