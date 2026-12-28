namespace ECommerce.Catalog.Dtos.Categories;

public sealed record class CreateCategoryDto
(
    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.CategoryNameMaxLength)]
    string Name,

    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.CategorySlugMaxLength)]
    [RegularExpression(Constants.SlugPattern, ErrorMessage = "{0} can only contain lowercase letters, numbers and single hyphens.")]
    string Slug,

    Guid? ParentCategoryId = null
);
