namespace ECommerce.Catalog.Extensions;

public static class CategoryExtensions
{
    extension(Category? category)
    {
        public CategoryDto? ToDto()
        {
            return category is null
                ? null
                : CreateDto(category, category.ParentCategory.ToAncestorDto(), category.ToDescendantDtos());
        }

        // Follows parents only. Including their children would bring in every other branch of the tree
        private CategoryDto? ToAncestorDto()
        {
            return category is null
                ? null
                : CreateDto(category, category.ParentCategory.ToAncestorDto(), []);
        }

        // Follows children only. Including their parent would loop back to where we came from
        private List<CategoryDto> ToDescendantDtos()
        {
            return category?.SubCategories is null
                ? []
                : [.. category.SubCategories.Select(x => CreateDto(x, null, x.ToDescendantDtos()))];
        }

        public void Update(UpdateCategoryDto updateCategoryDto)
        {
            if (category is null)
            {
                return;
            }

            category.Name = updateCategoryDto.Name;
            category.ParentCategoryId = updateCategoryDto.ParentCategoryId;
            category.Slug = updateCategoryDto.Slug;
        }

        public CategoryEventDto? ToEventData()
        {
            if (category is null)
            {
                return null;
            }

            CategoryEventDto categoryEventData = new
            (
                Id: category.Id,
                Name: category.Name,
                Slug: category.Slug
            );

            return categoryEventData;
        }
    }

    private static CategoryDto CreateDto(Category category, CategoryDto? parentCategory, List<CategoryDto> subCategories)
    {
        return new CategoryDto
        (
            Id: category.Id,
            CreatedAt: category.CreatedAt,
            UpdatedAt: category.UpdatedAt,
            Version: category.Version,
            Name: category.Name,
            Slug: category.Slug,
            ParentCategory: parentCategory,
            SubCategories: subCategories
        );
    }
}
