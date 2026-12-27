namespace ECommerce.Catalog.Dtos.Categories;

public sealed record class CreateCategoryDto
(
    string Name,
    string Slug,
    Guid? ParentCategoryId
);
