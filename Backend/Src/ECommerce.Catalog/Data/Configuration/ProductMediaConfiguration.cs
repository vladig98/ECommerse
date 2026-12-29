namespace ECommerce.Catalog.Data.Configuration;

public class ProductMediaConfiguration : BaseModelConfiguration<ProductMedia>
{
    public override void Configure(EntityTypeBuilder<ProductMedia> builder)
    {
        base.Configure(builder);

        builder.ToTable("ProductMedia", t =>
        {
            t.HasCheckConstraint(
                "CK_ProductMedia_DisplayOrder",
                $"\"{nameof(ProductMedia.DisplayOrder)}\" >= {Constants.ProductMediaMinDisplayOrder}");

            // ~* matches a pattern and ignores upper and lower case
            t.HasCheckConstraint(
                "CK_ProductMedia_Url",
                $"\"{nameof(ProductMedia.Url)}\" ~* '{Constants.WebUrlPattern}'");
        });

        builder.Property(pm => pm.Url)
            .HasMaxLength(Constants.ProductMediaUrlMaxLength)
            .IsRequired();

        builder.Property(pm => pm.AltText)
            .HasMaxLength(Constants.ProductMediaAltTextMaxLength);

        builder.Property(pm => pm.Type)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(pm => pm.DisplayOrder)
            .HasDefaultValue(0);

        builder.Property(pm => pm.IsPrimary)
            .HasDefaultValue(false);

        // Optional Variant association (for variant-specific photos)
        builder.HasOne(pm => pm.ProductVariant)
            .WithMany(pv => pv.Media)
            .HasForeignKey(pm => pm.ProductVariantId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
