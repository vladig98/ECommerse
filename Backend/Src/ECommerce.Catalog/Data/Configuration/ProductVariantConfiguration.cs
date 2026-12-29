namespace ECommerce.Catalog.Data.Configuration;

public class ProductVariantConfiguration : BaseModelConfiguration<ProductVariant>
{
    public override void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        base.Configure(builder);

        // Invariant, because some languages would write 0.01 as 0,01 and break the SQL
        builder.ToTable("ProductVariants", t => t.HasCheckConstraint(
            "CK_ProductVariants_BasePrice",
            FormattableString.Invariant(
                $"\"{nameof(ProductVariant.BasePrice)}\" BETWEEN {Constants.ProductVariantMinPrice} AND {Constants.ProductVariantMaxPrice}")));

        builder.Property(pv => pv.Sku)
            .HasMaxLength(Constants.ProductVariantSkuMaxLength)
            .IsRequired();

        builder.HasIndex(pv => pv.Sku)
            .IsUnique();

        builder.Property(pv => pv.BasePrice)
            .HasPrecision(Constants.DecimalPrecision, Constants.DecimalScale)
            .IsRequired();

        builder.Property(pv => pv.Gtin)
            .HasMaxLength(Constants.ProductVariantGtinMaxLength);

        builder.HasIndex(pv => pv.Gtin)
            .IsUnique()
            .HasFilter("\"Gtin\" IS NOT NULL");
    }
}
