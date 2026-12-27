namespace ECommerce.Catalog.Dtos.Categories;

public sealed record class UpdateCategoryDto
(
    string Name,
    string Slug,
    Guid? ParentCategoryId
);
