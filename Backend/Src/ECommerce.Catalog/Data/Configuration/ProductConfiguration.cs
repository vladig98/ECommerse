namespace ECommerce.Catalog.Data.Configuration;

public class ProductConfiguration : BaseModelConfiguration<Product>
{
    public override void Configure(EntityTypeBuilder<Product> builder)
    {
        base.Configure(builder);

        builder.ToTable("Products");

        builder.Property(p => p.Title)
            .HasMaxLength(Constants.ProductTitleMaxLength)
            .IsRequired();

        builder.Property(p => p.Slug)
            .HasMaxLength(Constants.ProductSlugMaxLength)
            .IsRequired();

        builder.HasIndex(p => p.Slug)
            .IsUnique();

        builder.Property(p => p.Description)
            .HasMaxLength(Constants.ProductDescriptionMaxLength);

        builder.Property(p => p.Brand)
            .HasMaxLength(Constants.ProductBrandNameMaxLength);

        builder.Property(p => p.IsActive)
            .HasDefaultValue(true);

        // One Product -> Many Variants
        builder.HasMany(p => p.Variants)
            .WithOne(v => v.Product)
            .HasForeignKey(v => v.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        // One Product -> Many Media items
        builder.HasMany(p => p.Media)
            .WithOne(m => m.Product)
            .HasForeignKey(m => m.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
