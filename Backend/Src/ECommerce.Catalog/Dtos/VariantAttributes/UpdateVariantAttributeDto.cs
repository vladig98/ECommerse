namespace ECommerce.Catalog.Dtos.VariantAttributes;

public sealed record class UpdateVariantAttributeDto
(
    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.VariantAttributeNameMaxLength)]
    string Name,

    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.VariantAttributeValueMaxLength)]
    string Value
);
