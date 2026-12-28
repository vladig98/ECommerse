namespace ECommerce.Catalog.Dtos.Products;

public sealed record class CreateProductDto
(
    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.ProductTitleMaxLength)]
    string Title,

    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.ProductSlugMaxLength)]
    [RegularExpression(Constants.SlugPattern, ErrorMessage = "{0} can only contain lowercase letters, numbers and single hyphens.")]
    string Slug,

    [StringLength(Constants.ProductDescriptionMaxLength)]
    string? Description,

    [StringLength(Constants.ProductBrandNameMaxLength)]
    string? Brand,

    bool IsActive,

    [NotEmptyGuid]
    Guid CategoryId,

    List<CreateProductMediaDto> ProductMedia,

    List<CreateProductVariantDto> ProductVariants
);
