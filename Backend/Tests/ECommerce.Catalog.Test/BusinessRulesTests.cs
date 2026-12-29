using ECommerce.Catalog.Attributes;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Catalog.Test;

// The rules are written as plain values on purpose. If they came from Constants, changing a constant
// by mistake would change the test along with it, and nothing would fail
public sealed class BusinessRulesTests
{
    private const int CategoryNameMaxLength = 100;
    private const int CategorySlugMaxLength = 120;

    private const int ProductTitleMaxLength = 200;
    private const int ProductSlugMaxLength = 220;
    private const int ProductDescriptionMaxLength = 2000;
    private const int ProductBrandMaxLength = 100;

    private const int VariantSkuMaxLength = 50;
    private const int VariantGtinMaxLength = 14;
    private const double VariantMinPrice = 0.01;
    private const double VariantMaxPrice = 1_000_000;
    private const int PricePrecision = 18;
    private const int PriceScale = 2;

    private const int MediaUrlMaxLength = 2048;
    private const int MediaAltTextMaxLength = 255;
    private const int MediaMinDisplayOrder = 0;

    private const int AttributeNameMaxLength = 50;
    private const int AttributeValueMaxLength = 100;

    private const int EventKeyMaxLength = 256;
    private const int EventTypeMaxLength = 128;
    private const int DeadLetterSourceMaxLength = 100;
    private const int DeadLetterEventTypeMaxLength = 255;

    private static readonly string[] ValidSlugs = ["laptop", "gaming-laptop-15", "123"];
    private static readonly string[] InvalidSlugs =
        ["Laptop", "gaming laptop", "gaming--laptop", "-laptop", "laptop-", "gaming_laptop", "лаптоп"];

    private static readonly string[] ValidUrls =
        ["https://cdn.example.com/laptop.jpg", "http://example.com", "https://example.com:8080/a.png?size=large"];
    private static readonly string[] InvalidUrls =
        ["laptop.jpg", "/images/laptop.jpg", "www.example.com/a.jpg", "https://", "https://not a url", "https:example.com", "https://example.com/a b.jpg", "https://example.com/a.jpg\n", "ftp://example.com/a.jpg", "javascript:alert(1)"];

    // --- What the DTOs are told to validate ---

    [Theory]
    [InlineData(typeof(CreateCategoryDto), nameof(CreateCategoryDto.Name), CategoryNameMaxLength)]
    [InlineData(typeof(UpdateCategoryDto), nameof(UpdateCategoryDto.Name), CategoryNameMaxLength)]
    [InlineData(typeof(CreateCategoryDto), nameof(CreateCategoryDto.Slug), CategorySlugMaxLength)]
    [InlineData(typeof(UpdateCategoryDto), nameof(UpdateCategoryDto.Slug), CategorySlugMaxLength)]
    [InlineData(typeof(CreateProductDto), nameof(CreateProductDto.Title), ProductTitleMaxLength)]
    [InlineData(typeof(UpdateProductDto), nameof(UpdateProductDto.Title), ProductTitleMaxLength)]
    [InlineData(typeof(CreateProductDto), nameof(CreateProductDto.Slug), ProductSlugMaxLength)]
    [InlineData(typeof(UpdateProductDto), nameof(UpdateProductDto.Slug), ProductSlugMaxLength)]
    [InlineData(typeof(CreateProductDto), nameof(CreateProductDto.Description), ProductDescriptionMaxLength)]
    [InlineData(typeof(UpdateProductDto), nameof(UpdateProductDto.Description), ProductDescriptionMaxLength)]
    [InlineData(typeof(CreateProductDto), nameof(CreateProductDto.Brand), ProductBrandMaxLength)]
    [InlineData(typeof(UpdateProductDto), nameof(UpdateProductDto.Brand), ProductBrandMaxLength)]
    [InlineData(typeof(CreateProductVariantDto), nameof(CreateProductVariantDto.Sku), VariantSkuMaxLength)]
    [InlineData(typeof(UpdateProductVariantDto), nameof(UpdateProductVariantDto.Sku), VariantSkuMaxLength)]
    [InlineData(typeof(CreateProductVariantDto), nameof(CreateProductVariantDto.Gtin), VariantGtinMaxLength)]
    [InlineData(typeof(UpdateProductVariantDto), nameof(UpdateProductVariantDto.Gtin), VariantGtinMaxLength)]
    [InlineData(typeof(CreateProductMediaDto), nameof(CreateProductMediaDto.Url), MediaUrlMaxLength)]
    [InlineData(typeof(UpdateProductMediaDto), nameof(UpdateProductMediaDto.Url), MediaUrlMaxLength)]
    [InlineData(typeof(CreateProductMediaDto), nameof(CreateProductMediaDto.AltText), MediaAltTextMaxLength)]
    [InlineData(typeof(UpdateProductMediaDto), nameof(UpdateProductMediaDto.AltText), MediaAltTextMaxLength)]
    [InlineData(typeof(CreateVariantAttributeDto), nameof(CreateVariantAttributeDto.Name), AttributeNameMaxLength)]
    [InlineData(typeof(UpdateVariantAttributeDto), nameof(UpdateVariantAttributeDto.Name), AttributeNameMaxLength)]
    [InlineData(typeof(CreateVariantAttributeDto), nameof(CreateVariantAttributeDto.Value), AttributeValueMaxLength)]
    [InlineData(typeof(UpdateVariantAttributeDto), nameof(UpdateVariantAttributeDto.Value), AttributeValueMaxLength)]
    public void TextHasMaxLength(Type dto, string field, int maxLength)
    {
        Assert.Equal(maxLength, GetAttribute<StringLengthAttribute>(dto, field).MaximumLength);
    }

    [Theory]
    [InlineData(typeof(CreateCategoryDto), nameof(CreateCategoryDto.Name))]
    [InlineData(typeof(UpdateCategoryDto), nameof(UpdateCategoryDto.Name))]
    [InlineData(typeof(CreateCategoryDto), nameof(CreateCategoryDto.Slug))]
    [InlineData(typeof(UpdateCategoryDto), nameof(UpdateCategoryDto.Slug))]
    [InlineData(typeof(CreateProductDto), nameof(CreateProductDto.Title))]
    [InlineData(typeof(UpdateProductDto), nameof(UpdateProductDto.Title))]
    [InlineData(typeof(CreateProductDto), nameof(CreateProductDto.Slug))]
    [InlineData(typeof(UpdateProductDto), nameof(UpdateProductDto.Slug))]
    [InlineData(typeof(CreateProductVariantDto), nameof(CreateProductVariantDto.Sku))]
    [InlineData(typeof(UpdateProductVariantDto), nameof(UpdateProductVariantDto.Sku))]
    [InlineData(typeof(CreateProductMediaDto), nameof(CreateProductMediaDto.Url))]
    [InlineData(typeof(UpdateProductMediaDto), nameof(UpdateProductMediaDto.Url))]
    [InlineData(typeof(CreateVariantAttributeDto), nameof(CreateVariantAttributeDto.Name))]
    [InlineData(typeof(UpdateVariantAttributeDto), nameof(UpdateVariantAttributeDto.Name))]
    [InlineData(typeof(CreateVariantAttributeDto), nameof(CreateVariantAttributeDto.Value))]
    [InlineData(typeof(UpdateVariantAttributeDto), nameof(UpdateVariantAttributeDto.Value))]
    public void TextIsRequired(Type dto, string field)
    {
        Assert.False(GetAttribute<RequiredAttribute>(dto, field).AllowEmptyStrings);
    }

    [Theory]
    [InlineData(typeof(CreateCategoryDto))]
    [InlineData(typeof(UpdateCategoryDto))]
    [InlineData(typeof(CreateProductDto))]
    [InlineData(typeof(UpdateProductDto))]
    public void SlugCanOnlyContainLowercaseLettersNumbersAndSingleHyphens(Type dto)
    {
        RegularExpressionAttribute pattern = GetAttribute<RegularExpressionAttribute>(dto, "Slug");

        Assert.All(ValidSlugs, x => Assert.True(pattern.IsValid(x), $"'{x}' should be accepted."));
        Assert.All(InvalidSlugs, x => Assert.False(pattern.IsValid(x), $"'{x}' should be rejected."));
    }

    [Theory]
    [InlineData(typeof(CreateProductVariantDto))]
    [InlineData(typeof(UpdateProductVariantDto))]
    public void PriceMustBeWithinItsRange(Type dto)
    {
        RangeAttribute range = GetAttribute<RangeAttribute>(dto, nameof(CreateProductVariantDto.BasePrice));

        Assert.Equal(VariantMinPrice, range.Minimum);
        Assert.Equal(VariantMaxPrice, range.Maximum);
        Assert.False(range.IsValid(0m));
        Assert.False(range.IsValid(-1m));
    }

    [Theory]
    [InlineData(typeof(CreateProductVariantDto))]
    [InlineData(typeof(UpdateProductVariantDto))]
    public void VariantCannotHaveTheSameAttributeTwice(Type dto)
    {
        NoDuplicatesAttribute noDuplicates = GetAttribute<NoDuplicatesAttribute>(dto, nameof(CreateProductVariantDto.Attributes));
        Guid id = Guid.NewGuid();

        Assert.False(noDuplicates.IsValid(new List<Guid> { id, Guid.NewGuid(), id }));
        Assert.True(noDuplicates.IsValid(new List<Guid> { id, Guid.NewGuid() }));
        Assert.True(noDuplicates.IsValid(new List<Guid>()));
    }

    [Theory]
    [InlineData(typeof(CreateProductDto))]
    [InlineData(typeof(UpdateProductDto))]
    public void ProductMustHaveCategory(Type dto)
    {
        NotEmptyGuidAttribute notEmpty = GetAttribute<NotEmptyGuidAttribute>(dto, nameof(CreateProductDto.CategoryId));

        Assert.False(notEmpty.IsValid(Guid.Empty));
        Assert.True(notEmpty.IsValid(Guid.NewGuid()));
    }

    [Theory]
    [InlineData(typeof(CreateProductMediaDto))]
    [InlineData(typeof(UpdateProductMediaDto))]
    public void MediaUrlMustBeFullWebUrl(Type dto)
    {
        WebUrlAttribute webUrl = GetAttribute<WebUrlAttribute>(dto, nameof(CreateProductMediaDto.Url));

        Assert.All(ValidUrls, x => Assert.True(webUrl.IsValid(x), $"'{x}' should be accepted."));
        Assert.All(InvalidUrls, x => Assert.False(webUrl.IsValid(x), $"'{x}' should be rejected."));
    }

    [Theory]
    [InlineData(typeof(CreateProductMediaDto))]
    [InlineData(typeof(UpdateProductMediaDto))]
    public void DisplayOrderCannotBeNegative(Type dto)
    {
        RangeAttribute range = GetAttribute<RangeAttribute>(dto, nameof(CreateProductMediaDto.DisplayOrder));

        Assert.False(range.IsValid(MediaMinDisplayOrder - 1));
        Assert.True(range.IsValid(MediaMinDisplayOrder));
        Assert.True(range.IsValid(int.MaxValue));
    }

    [Theory]
    [InlineData(typeof(CreateProductMediaDto))]
    [InlineData(typeof(UpdateProductMediaDto))]
    public void MediaTypeMustExist(Type dto)
    {
        EnumDataTypeAttribute mediaType = GetAttribute<EnumDataTypeAttribute>(dto, nameof(CreateProductMediaDto.Type));

        Assert.Equal(typeof(MediaType), mediaType.EnumType);
    }

    // --- What the database is told to enforce ---

    [Theory]
    [InlineData(typeof(Category), nameof(Category.Name), CategoryNameMaxLength)]
    [InlineData(typeof(Category), nameof(Category.Slug), CategorySlugMaxLength)]
    [InlineData(typeof(Product), nameof(Product.Title), ProductTitleMaxLength)]
    [InlineData(typeof(Product), nameof(Product.Slug), ProductSlugMaxLength)]
    [InlineData(typeof(Product), nameof(Product.Description), ProductDescriptionMaxLength)]
    [InlineData(typeof(Product), nameof(Product.Brand), ProductBrandMaxLength)]
    [InlineData(typeof(ProductVariant), nameof(ProductVariant.Sku), VariantSkuMaxLength)]
    [InlineData(typeof(ProductVariant), nameof(ProductVariant.Gtin), VariantGtinMaxLength)]
    [InlineData(typeof(ProductMedia), nameof(ProductMedia.Url), MediaUrlMaxLength)]
    [InlineData(typeof(ProductMedia), nameof(ProductMedia.AltText), MediaAltTextMaxLength)]
    [InlineData(typeof(VariantAttributeModel), nameof(VariantAttributeModel.Value), AttributeValueMaxLength)]
    [InlineData(typeof(EventMessage), nameof(EventMessage.Key), EventKeyMaxLength)]
    [InlineData(typeof(EventMessage), nameof(EventMessage.EventType), EventTypeMaxLength)]
    [InlineData(typeof(DeadLetterMessage), nameof(DeadLetterMessage.Source), DeadLetterSourceMaxLength)]
    [InlineData(typeof(DeadLetterMessage), nameof(DeadLetterMessage.EventType), DeadLetterEventTypeMaxLength)]
    public void ColumnHasMaxLength(Type entity, string property, int maxLength)
    {
        Assert.Equal($"character varying({maxLength})", GetProperty(entity, property).GetColumnType());
    }

    // Citext has no length of its own, so EF ignores HasMaxLength and only the check constraint enforces the limit
    [Fact]
    public void AttributeNameIgnoresCaseAndHasMaxLength()
    {
        Assert.Equal("citext", GetProperty(typeof(VariantAttributeModel), nameof(VariantAttributeModel.Name)).GetColumnType());

        ICheckConstraint constraint = Assert.Single(GetEntity(typeof(VariantAttributeModel)).GetCheckConstraints());
        Assert.Equal($"char_length(\"Name\") <= {AttributeNameMaxLength}", constraint.Sql);
    }

    [Fact]
    public void PriceIsStoredWithTwoDecimals()
    {
        Assert.Equal(
            $"numeric({PricePrecision},{PriceScale})",
            GetProperty(typeof(ProductVariant), nameof(ProductVariant.BasePrice)).GetColumnType());
    }

    [Theory]
    [InlineData(typeof(Category), nameof(Category.Slug))]
    [InlineData(typeof(Product), nameof(Product.Slug))]
    [InlineData(typeof(ProductVariant), nameof(ProductVariant.Sku))]
    [InlineData(typeof(ProductVariant), nameof(ProductVariant.Gtin), "\"Gtin\" IS NOT NULL")]
    [InlineData(typeof(VariantAttributeModel), $"{nameof(VariantAttributeModel.Name)},{nameof(VariantAttributeModel.Value)}")]
    public void ValueIsUnique(Type entity, string properties, string? filter = null)
    {
        IIndex index = Assert.Single(
            GetEntity(entity).GetIndexes(),
            x => string.Join(',', x.Properties.Select(p => p.Name)) == properties);

        Assert.True(index.IsUnique, $"{entity.Name}.{properties} should be unique.");
        Assert.Equal(filter, index.GetFilter());
    }

    [Theory]
    [InlineData(typeof(Category), nameof(Category.ParentCategoryId), DeleteBehavior.Restrict)]
    [InlineData(typeof(Product), nameof(Product.CategoryId), DeleteBehavior.Restrict)]
    [InlineData(typeof(ProductVariantAttributeModel), nameof(ProductVariantAttributeModel.AttributeId), DeleteBehavior.Restrict)]
    [InlineData(typeof(ProductVariantAttributeModel), nameof(ProductVariantAttributeModel.VariantId), DeleteBehavior.Cascade)]
    [InlineData(typeof(ProductVariant), nameof(ProductVariant.ProductId), DeleteBehavior.Cascade)]
    [InlineData(typeof(ProductMedia), nameof(ProductMedia.ProductId), DeleteBehavior.Cascade)]
    [InlineData(typeof(ProductMedia), nameof(ProductMedia.ProductVariantId), DeleteBehavior.SetNull)]
    public void DeletingParentHasExpectedEffect(Type entity, string foreignKey, DeleteBehavior expected)
    {
        IForeignKey key = Assert.Single(GetEntity(entity).GetForeignKeys(), x => x.Properties.Single().Name == foreignKey);
        Assert.Equal(expected, key.DeleteBehavior);
    }

    [Theory]
    [InlineData(typeof(Product), nameof(Product.IsActive), true)]
    [InlineData(typeof(ProductMedia), nameof(ProductMedia.DisplayOrder), 0)]
    [InlineData(typeof(ProductMedia), nameof(ProductMedia.IsPrimary), false)]
    public void ColumnHasDefaultValue(Type entity, string property, object expected)
    {
        Assert.Equal(expected, GetProperty(entity, property).GetDefaultValue());
    }

    [Fact]
    public void EveryModelChecksItsVersionOnSave()
    {
        List<IEntityType> models = [.. GetModel().GetEntityTypes().Where(x => typeof(BaseModel).IsAssignableFrom(x.ClrType))];

        Assert.NotEmpty(models);
        Assert.All(models, x => Assert.True(x.FindProperty(nameof(BaseModel.Version))!.IsConcurrencyToken, x.Name));
    }

    // --- Helpers ---

    // Record attributes belong to the constructor parameters, not to the properties
    private static T GetAttribute<T>(Type dto, string field) where T : Attribute
    {
        ParameterInfo parameter = dto.GetConstructors().Single().GetParameters().Single(x => x.Name == field);
        T? attribute = parameter.GetCustomAttribute<T>();

        Assert.True(attribute is not null, $"{dto.Name}.{field} is missing [{typeof(T).Name}].");
        return attribute;
    }

    // The model that migrations are made from. The normal one leaves out details such as check constraints
    private static IModel GetModel()
    {
        DbContextOptions<MainDbContext> options = new DbContextOptionsBuilder<MainDbContext>().UseNpgsql("Host=unused").Options;
        using MainDbContext context = new(options);

        return context.GetService<IDesignTimeModel>().Model;
    }

    private static IEntityType GetEntity(Type entity) => GetModel().FindEntityType(entity)!;

    private static IProperty GetProperty(Type entity, string property) => GetEntity(entity).FindProperty(property)!;
}