namespace ECommerce.Catalog.Models;

public class Category : BaseModel
{
    public required string Name { get; set; }

    public required string Slug { get; set; }

    public Guid? ParentCategoryId { get; set; }
    public Category? ParentCategory { get; set; }

    public ICollection<Category> SubCategories { get; set; } = [];

    public ICollection<Product> Products { get; set; } = [];
}
