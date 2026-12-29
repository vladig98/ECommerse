namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class VariantAttributeExtensionsTests
{
    [Fact]
    public void ToModelMapsEveryField()
    {
        VariantAttributeModel attribute = new CreateVariantAttributeDto("Color", "Red").ToModel();

        Assert.Equal("Color", attribute.Name);
        Assert.Equal("Red", attribute.Value);
        Assert.NotEqual(Guid.Empty, attribute.Id);
    }

    [Fact]
    public void UpdateReplacesOnlyEditableFields()
    {
        VariantAttributeModel attribute = CreateAttribute();
        (Guid id, DateTime createdAt, Guid version) = (attribute.Id, attribute.CreatedAt, attribute.Version);

        attribute.Update(new UpdateVariantAttributeDto("Size", "Large"));

        Assert.Equal("Size", attribute.Name);
        Assert.Equal("Large", attribute.Value);
        Assert.Equal((id, createdAt, version), (attribute.Id, attribute.CreatedAt, attribute.Version));
    }

    [Fact]
    public void ToDtoMapsEveryField()
    {
        VariantAttributeModel attribute = CreateAttribute();

        VariantAttributeDto expected = new(attribute.Id, attribute.CreatedAt, attribute.UpdatedAt, attribute.Version, "Color", "Red");

        Assert.Equal(expected, attribute.ToDto());
    }

    [Fact]
    public void ToEventDataMapsEveryField()
    {
        VariantAttributeModel attribute = CreateAttribute();

        Assert.Equal(new VariantAttributeEventDto(attribute.Id, "Color", "Red"), attribute.ToEventData());
    }

    private static VariantAttributeModel CreateAttribute() => new()
    {
        Name = "Color",
        Value = "Red",
        CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        UpdatedAt = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc),
        Version = Guid.NewGuid()
    };
}