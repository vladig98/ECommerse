namespace ECommerce.Catalog.Data.Configuration;

public class DeadLetterMessageConfiguration : BaseModelConfiguration<DeadLetterMessage>
{
    public override void Configure(EntityTypeBuilder<DeadLetterMessage> builder)
    {
        base.Configure(builder);

        builder.ToTable("DeadLetterMessages");

        builder.Property(e => e.Source)
            .HasMaxLength(Constants.DeadLetterSourceMaxLength)
            .IsRequired();

        builder.Property(e => e.EventType)
            .HasMaxLength(Constants.DeadLetterEventTypeMaxLength);

        builder.Property(e => e.ErrorReason)
            .IsRequired();

        builder.Property(e => e.Payload)
            .HasColumnType("jsonb")
            .IsRequired();
    }
}
