namespace ECommerce.Catalog.Dtos.ProductVariants;

public sealed record class CreateProductVariantDto
(
    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.ProductVariantSkuMaxLength)]
    string Sku,

    [Range(Constants.ProductVariantMinPrice, Constants.ProductVariantMaxPrice)]
    decimal BasePrice,

    [StringLength(Constants.ProductVariantGtinMaxLength)]
    string? Gtin,

    List<CreateProductMediaDto> Media,

    [NoDuplicates]
    List<Guid> Attributes
);
