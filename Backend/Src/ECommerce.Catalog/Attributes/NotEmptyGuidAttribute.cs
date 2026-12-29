namespace ECommerce.Catalog.Attributes;

// [Required] only rejects null, so it accepts an all-zero Guid
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NotEmptyGuidAttribute() : ValidationAttribute("The {0} field must not be an empty ID.")
{
    public override bool IsValid(object? value)
    {
        return value is not Guid id || id != Guid.Empty;
    }
}
