namespace ECommerce.Catalog.Dtos.ProductVariants;

public sealed record class UpdateProductVariantDto
(
    Guid Id,
    string Sku,
    decimal BasePrice,
    string? Gtin,
    List<UpdateProductMediaDto> Media,
    List<Guid> Attributes
);
