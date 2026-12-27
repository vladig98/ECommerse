namespace ECommerce.Catalog.Services;

/// <summary>
/// Generates GUIDs using the built-in .NET methods.
/// </summary>
public class GuidGenerator : IGuidGenerator
{
    /// <inheritdoc />
    public Guid NewV4()
    {
        return Guid.NewGuid();
    }

    /// <inheritdoc />
    public Guid NewV7()
    {
        return Guid.CreateVersion7();
    }
}
