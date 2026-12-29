namespace ECommerce.Catalog.Attributes;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NoDuplicatesAttribute() : ValidationAttribute("The {0} field must not contain the same ID twice.")
{
    public override bool IsValid(object? value)
    {
        return value is not IEnumerable<Guid> ids || ids.GroupBy(x => x).All(x => x.Count() == 1);
    }
}
