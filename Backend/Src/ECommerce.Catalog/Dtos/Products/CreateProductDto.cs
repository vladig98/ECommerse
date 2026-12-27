namespace ECommerce.Catalog.Dtos.Products;

public sealed record class CreateProductDto
(
    string Title,
    string Slug,
    string? Description,
    string? Brand,
    bool IsActive,
    Guid CategoryId,
    List<CreateProductMediaDto> ProductMedia,
    List<CreateProductVariantDto> ProductVariants
);
