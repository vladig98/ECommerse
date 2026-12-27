namespace ECommerce.Catalog.Dtos.ProductVariants;

public sealed record class CreateProductVariantDto
(
    string Sku,
    decimal BasePrice,
    string? Gtin,
    List<CreateProductMediaDto> Media,
    List<Guid> Attributes
);
