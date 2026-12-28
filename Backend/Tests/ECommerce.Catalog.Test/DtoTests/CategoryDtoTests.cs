namespace ECommerce.Catalog.Test.DtoTests;

public class CategoryDtoTests
{
    #region Extension Tests: ToDto

    [Fact]
    public void ToDtoReturnsNullWhenCategoryIsNull()
    {
        // Arrange
        Category? category = null;

        // Act
        CategoryDto? dto = category.ToDto();

        // Assert
        Assert.Null(dto);
    }

    [Fact]
    public void ToDtoMapsAllBasicPropertiesCorrectly()
    {
        // Arrange
        Category category = new()
        {
            Id = Guid.NewGuid(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Version = Guid.NewGuid(),
            Name = "Electronics",
            Slug = "electronics",
            ParentCategory = null,
            SubCategories = []
        };

        // Act
        CategoryDto? dto = category.ToDto();

        // Assert
        Assert.NotNull(dto);
        Assert.Equal(category.Id, dto.Id);
        Assert.Equal(category.CreatedAt, dto.CreatedAt);
        Assert.Equal(category.UpdatedAt, dto.UpdatedAt);
        Assert.Equal(category.Version, dto.Version);
        Assert.Equal(category.Name, dto.Name);
        Assert.Equal(category.Slug, dto.Slug);
        Assert.Null(dto.ParentCategory);
        Assert.Empty(dto.SubCategories);
    }

    [Fact]
    public void ToDtoHandlesNullSubCategoriesCollectionOnEntity()
    {
        // Arrange
        Category category = new()
        {
            Id = Guid.NewGuid(),
            Name = "Hardware",
            Slug = "hardware",
            SubCategories = null!
        };

        // Act
        CategoryDto? dto = category.ToDto();

        // Assert
        Assert.NotNull(dto);
        Assert.NotNull(dto.SubCategories);
        Assert.Empty(dto.SubCategories);
    }

    [Fact]
    public void ToDtoRecursivelyMapsParentAndSubCategories()
    {
        // Arrange
        Category parentCategory = new()
        {
            Id = Guid.NewGuid(),
            Name = "Computers",
            Slug = "computers"
        };

        Category subCategory = new()
        {
            Id = Guid.NewGuid(),
            Name = "Gaming Laptops",
            Slug = "gaming-laptops"
        };

        Category category = new()
        {
            Id = Guid.NewGuid(),
            Name = "Laptops",
            Slug = "laptops",
            ParentCategory = parentCategory,
            SubCategories = [subCategory]
        };

        // Act
        CategoryDto? dto = category.ToDto();

        // Assert
        Assert.NotNull(dto);

        // Verify Parent Mapping
        Assert.NotNull(dto.ParentCategory);
        Assert.Equal(parentCategory.Id, dto.ParentCategory.Id);
        Assert.Equal("Computers", dto.ParentCategory.Name);

        // Verify Child Collection Mapping
        Assert.Single(dto.SubCategories);
        Assert.Equal(subCategory.Id, dto.SubCategories[0]?.Id);
        Assert.Equal("Gaming Laptops", dto.SubCategories[0]?.Name);
    }

    #endregion

    #region Extension Tests: ToEventData

    [Fact]
    public void ToEventDataMapsCorrectFields()
    {
        // Arrange
        Category category = new()
        {
            Id = Guid.NewGuid(),
            Name = "Home & Kitchen",
            Slug = "home-kitchen"
        };

        // Act
        CategoryEventDto? eventData = category.ToEventData();

        // Assert
        Assert.NotNull(eventData);
        Assert.Equal(category.Id, eventData.Id);
        Assert.Equal(category.Name, eventData.Name);
        Assert.Equal(category.Slug, eventData.Slug);
    }

    [Fact]
    public void ToEventDataReturnsNullWhenCategoryIsNull()
    {
        // Arrange
        Category? category = null;

        // Act & Assert
        CategoryEventDto? eventData = category.ToEventData();
        Assert.Null(eventData);
    }

    #endregion

    #region DTO Contract & Equality Tests

    [Fact]
    public void CategoryDtoRecordValueEqualityWorksAsExpected()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        DateTime now = DateTime.UtcNow;
        Guid version = Guid.NewGuid();
        List<CategoryDto> subCategories = [];

        CategoryDto dto1 = new(id, now, now, version, "Phones", "phones", null, subCategories);
        CategoryDto dto2 = new(id, now, now, version, "Phones", "phones", null, subCategories);

        // Act & Assert
        Assert.Equal(dto1, dto2);
    }

    [Fact]
    public void CreateCategoryDtoRecordInstantiatesCorrectly()
    {
        // Arrange
        Guid? parentId = Guid.NewGuid();

        // Act
        CreateCategoryDto dto = new("Smartphones", "smartphones", parentId);

        // Assert
        Assert.Equal("Smartphones", dto.Name);
        Assert.Equal("smartphones", dto.Slug);
        Assert.Equal(parentId, dto.ParentCategoryId);
    }

    [Fact]
    public void UpdateCategoryDtoRecordValueEqualityWorksAsExpected()
    {
        // Arrange
        Guid parentId = Guid.NewGuid();
        UpdateCategoryDto dto1 = new("Audio", "audio", parentId);
        UpdateCategoryDto dto2 = new("Audio", "audio", parentId);

        // Assert
        Assert.Equal(dto1, dto2);
    }

    #endregion

    #region Serialization Tests

    [Fact]
    public void CategoryDtoSerializesAndDeserializesCorrectly()
    {
        // Arrange
        CategoryDto original = new(
            Id: Guid.NewGuid(),
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow,
            Version: Guid.NewGuid(),
            Name: "Monitors",
            Slug: "monitors",
            ParentCategory: null,
            SubCategories: []
        );

        // Act
        string json = JsonSerializer.Serialize(original);
        CategoryDto? deserialized = JsonSerializer.Deserialize<CategoryDto>(json);

        // Assert
        Assert.NotNull(deserialized);
        Assert.Equal(original.Id, deserialized.Id);
        Assert.Equal(original.Name, deserialized.Name);
        Assert.Equal(original.Slug, deserialized.Slug);
    }

    #endregion

    [Fact]
    public void ToDtoLeavesSiblingsOutOfTheParent()
    {
        // Arrange
        Category root = new() { Name = "Electronics", Slug = "electronics" };
        Category laptops = new() { Name = "Laptops", Slug = "laptops", ParentCategory = root };
        Category phones = new() { Name = "Phones", Slug = "phones", ParentCategory = root };
        root.SubCategories = [laptops, phones];

        // Act
        CategoryDto? laptopsDto = laptops.ToDto();
        CategoryDto? rootDto = root.ToDto();

        // Assert
        Assert.Equal("Electronics", laptopsDto?.ParentCategory?.Name);
        Assert.Empty(laptopsDto!.ParentCategory!.SubCategories);
        Assert.Equal(["Laptops", "Phones"], rootDto?.SubCategories.Select(x => x.Name));
        Assert.All(rootDto!.SubCategories, x => Assert.Null(x.ParentCategory));
    }
}