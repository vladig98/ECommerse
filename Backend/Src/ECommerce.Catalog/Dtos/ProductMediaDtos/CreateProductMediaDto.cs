namespace ECommerce.Catalog.Dtos.ProductMediaDtos;

public sealed record class CreateProductMediaDto
(
    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.ProductMediaUrlMaxLength)]
    string Url,

    [StringLength(Constants.ProductMediaAltTextMaxLength)]
    string? AltText,

    [EnumDataType(typeof(MediaType))]
    MediaType Type,

    int DisplayOrder,

    bool IsPrimary
);