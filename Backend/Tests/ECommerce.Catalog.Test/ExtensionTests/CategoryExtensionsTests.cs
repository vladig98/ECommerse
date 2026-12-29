using System.Collections;

namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class CategoryExtensionsTests
{
    [Fact]
    public void ToModelMapsEveryField()
    {
        CreateCategoryDto dto = new("Laptops", "laptops", Guid.NewGuid());

        Category category = dto.ToModel();

        Assert.Equal(dto.Name, category.Name);
        Assert.Equal(dto.Slug, category.Slug);
        Assert.Equal(dto.ParentCategoryId, category.ParentCategoryId);
        Assert.NotEqual(Guid.Empty, category.Id);
    }

    [Fact]
    public void UpdateReplacesOnlyEditableFields()
    {
        Category category = CreateCategory();
        (Guid id, DateTime createdAt, Guid version) = (category.Id, category.CreatedAt, category.Version);
        UpdateCategoryDto dto = new("Notebooks", "notebooks", Guid.NewGuid());

        category.Update(dto);

        Assert.Equal(dto.Name, category.Name);
        Assert.Equal(dto.Slug, category.Slug);
        Assert.Equal(dto.ParentCategoryId, category.ParentCategoryId);
        Assert.Equal((id, createdAt, version), (category.Id, category.CreatedAt, category.Version));
    }

    [Fact]
    public void UpdateMovesCategoryToTopLevelWhenParentIsNull()
    {
        Category category = CreateCategory();
        category.ParentCategoryId = Guid.NewGuid();

        category.Update(new UpdateCategoryDto("Laptops", "laptops", null));

        Assert.Null(category.ParentCategoryId);
    }

    [Fact]
    public void ToDtoMapsEveryField()
    {
        Category category = CreateCategory();

        CategoryDto expected = new(category.Id, category.CreatedAt, category.UpdatedAt, category.Version, "Laptops", "laptops", null, []);

        Assert.Equivalent(expected, category.ToDto(), strict: true);
    }

    [Fact]
    public void ToDtoFollowsParentsUpAndSubcategoriesDown()
    {
        // Electronics -> Laptops -> Gaming, with Phones next to Laptops
        Category electronics = new() { Name = "Electronics", Slug = "electronics" };
        Category laptops = new() { Name = "Laptops", Slug = "laptops", ParentCategory = electronics };
        Category phones = new() { Name = "Phones", Slug = "phones", ParentCategory = electronics };
        Category gaming = new() { Name = "Gaming", Slug = "gaming", ParentCategory = laptops };
        electronics.SubCategories = new ReadOnceCollection(laptops, phones);
        laptops.SubCategories = new ReadOnceCollection(gaming);

        CategoryDto top = electronics.ToDto()!;
        CategoryDto bottom = gaming.ToDto()!;

        Assert.Equal(["Laptops", "Phones"], top.SubCategories.Select(x => x.Name));
        Assert.Equal("Gaming", Assert.Single(top.SubCategories[0].SubCategories).Name);
        Assert.Equal("Laptops", bottom.ParentCategory?.Name);
        Assert.Equal("Electronics", bottom.ParentCategory?.ParentCategory?.Name);
    }

    // EF fills in both sides, so a parent and its child point at each other. Following both would never end.
    // The read-once list fails the test on the second visit, before the loop can crash the whole run
    [Fact]
    public void ToDtoDoesNotLoopBetweenParentAndSubcategory()
    {
        Category parent = new() { Name = "Electronics", Slug = "electronics" };
        Category child = new() { Name = "Laptops", Slug = "laptops", ParentCategory = parent };
        parent.SubCategories = new ReadOnceCollection(child);

        CategoryDto parentDto = parent.ToDto()!;
        CategoryDto childDto = child.ToDto()!;

        Assert.Null(Assert.Single(parentDto.SubCategories).ParentCategory);
        Assert.Empty(childDto.ParentCategory!.SubCategories);
    }

    [Fact]
    public void ToEventDataMapsEveryField()
    {
        Category category = CreateCategory();

        Assert.Equal(new CategoryEventDto(category.Id, "Laptops", "laptops"), category.ToEventData());
    }

    [Fact]
    public void MissingCategoryIsHandled()
    {
        Category? category = null;

        category.Update(new UpdateCategoryDto("Laptops", "laptops", null));

        Assert.Null(category.ToDto());
        Assert.Null(category.ToEventData());
    }

    [Fact]
    public void ToDtoHandlesMissingSubcategories()
    {
        Category category = CreateCategory();
        category.SubCategories = null!;

        Assert.Empty(category.ToDto()!.SubCategories);
    }

    private static Category CreateCategory() => new()
    {
        Name = "Laptops",
        Slug = "laptops",
        CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        UpdatedAt = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc),
        Version = Guid.NewGuid()
    };

    private sealed class ReadOnceCollection(params Category[] categories) : ICollection<Category>
    {
        private bool _wasRead;

        public int Count => categories.Length;

        public bool IsReadOnly => true;

        public IEnumerator<Category> GetEnumerator()
        {
            Assert.False(_wasRead, "ToDto went back to a category it had already mapped.");
            _wasRead = true;

            return categories.AsEnumerable().GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public bool Contains(Category item) => categories.Contains(item);

        public void Add(Category item) => throw new NotSupportedException();

        public bool Remove(Category item) => throw new NotSupportedException();

        public void Clear() => throw new NotSupportedException();

        public void CopyTo(Category[] array, int arrayIndex) => throw new NotSupportedException();
    }
}