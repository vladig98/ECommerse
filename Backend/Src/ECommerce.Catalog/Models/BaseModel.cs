namespace ECommerce.Catalog.Models;

public abstract class BaseModel
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    [ConcurrencyCheck]
    public Guid Version { get; set; }
}
