namespace ECommerce.Catalog.Dtos.ProductMediaDtos;

public sealed record class UpdateProductMediaDto
(
    Guid Id,

    [Required(AllowEmptyStrings = false)]
    [StringLength(Constants.ProductMediaUrlMaxLength)]
    [WebUrl]
    string Url,

    [StringLength(Constants.ProductMediaAltTextMaxLength)]
    string? AltText,

    [EnumDataType(typeof(MediaType))]
    MediaType Type,

    [Range(Constants.ProductMediaMinDisplayOrder, int.MaxValue)]
    int DisplayOrder,

    bool IsPrimary
);
