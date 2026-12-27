namespace ECommerce.Catalog.Models;

public class Product : BaseModel
{
    public required string Title { get; set; }

    public required string Slug { get; set; }

    public string? Description { get; set; }

    public string? Brand { get; set; }

    public bool IsActive { get; set; } = true;

    public Guid CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public ICollection<ProductMedia> Media { get; set; } = [];

    public ICollection<ProductVariant> Variants { get; set; } = [];
}
