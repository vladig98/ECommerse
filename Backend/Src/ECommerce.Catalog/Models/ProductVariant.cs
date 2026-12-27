namespace ECommerce.Catalog.Models;

public class ProductVariant : BaseModel
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public required string Sku { get; set; }

    public decimal BasePrice { get; set; }

    public string? Gtin { get; set; }

    public StockStatus StockStatus { get; set; }

    public ICollection<ProductVariantAttributeModel> VariantAttributes { get; set; } = [];

    public ICollection<ProductMedia> Media { get; set; } = [];
}
