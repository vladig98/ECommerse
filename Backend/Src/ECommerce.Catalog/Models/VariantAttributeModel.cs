namespace ECommerce.Catalog.Models;

public class VariantAttributeModel : BaseModel
{
    public required string Name { get; set; }

    public required string Value { get; set; }

    public ICollection<ProductVariantAttributeModel> ProductVariants { get; set; } = [];
}
