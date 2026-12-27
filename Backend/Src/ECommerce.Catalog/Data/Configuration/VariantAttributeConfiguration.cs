namespace ECommerce.Catalog.Data.Configuration;

public class VariantAttributeConfiguration : BaseModelConfiguration<VariantAttributeModel>
{
    public override void Configure(EntityTypeBuilder<VariantAttributeModel> builder)
    {
        base.Configure(builder);

        builder.ToTable("VariantAttributes", t => t.HasCheckConstraint(
            "CK_VariantAttributes_Name_Length",
            $"char_length(\"{nameof(VariantAttributeModel.Name)}\") <= {Constants.VariantAttributeNameMaxLength}"));

        builder.Property(va => va.Name)
            .HasColumnType("citext")
            .HasMaxLength(Constants.VariantAttributeNameMaxLength)
            .IsRequired();

        builder.Property(va => va.Value)
            .HasMaxLength(Constants.VariantAttributeValueMaxLength)
            .IsRequired();

        builder.HasIndex(va => new { va.Name, va.Value })
            .IsUnique();
    }
}
