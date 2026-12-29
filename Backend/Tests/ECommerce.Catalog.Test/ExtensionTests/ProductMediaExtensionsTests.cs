namespace ECommerce.Catalog.Test.ExtensionTests;

public sealed class ProductMediaExtensionsTests
{
    [Fact]
    public void ToModelMapsEveryFieldWhenCreating()
    {
        AssertMapped(new CreateProductMediaDto("a.mp4", "Text", MediaType.Video, 3, true).ToModel());
    }

    [Fact]
    public void ToModelMapsEveryFieldWhenAddedByAnUpdate()
    {
        ProductMedia media = new UpdateProductMediaDto(Guid.Empty, "a.mp4", "Text", MediaType.Video, 3, true).ToModel();

        AssertMapped(media);
        Assert.NotEqual(Guid.Empty, media.Id);
    }

    [Fact]
    public void UpdateReplacesOnlyEditableFields()
    {
        ProductMedia media = CreateMedia();
        (Guid id, DateTime createdAt, Guid version) = (media.Id, media.CreatedAt, media.Version);

        media.Update(new UpdateProductMediaDto(media.Id, "a.mp4", "Text", MediaType.Video, 3, true));

        AssertMapped(media);
        Assert.Equal((id, createdAt, version), (media.Id, media.CreatedAt, media.Version));
    }

    [Fact]
    public void ToDtoMapsEveryField()
    {
        ProductMedia media = CreateMedia();

        ProductMediaDto expected = new(
            media.Id, media.CreatedAt, media.UpdatedAt, media.Version, "old.glb", null, MediaType.Model3D, 7, false);

        Assert.Equal(expected, media.ToDto());
    }

    [Fact]
    public void ToEventDataMapsEveryField()
    {
        ProductMedia media = CreateMedia();

        Assert.Equal(new ProductMediaEventDto(media.Id, "old.glb", null, MediaType.Model3D, 7, false), media.ToEventData());
    }

    private static void AssertMapped(ProductMedia media)
    {
        Assert.Equal("a.mp4", media.Url);
        Assert.Equal("Text", media.AltText);
        Assert.Equal(MediaType.Video, media.Type);
        Assert.Equal(3, media.DisplayOrder);
        Assert.True(media.IsPrimary);
    }

    private static ProductMedia CreateMedia() => new()
    {
        Url = "old.glb",
        AltText = null,
        Type = MediaType.Model3D,
        DisplayOrder = 7,
        IsPrimary = false,
        CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        UpdatedAt = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc),
        Version = Guid.NewGuid()
    };
}