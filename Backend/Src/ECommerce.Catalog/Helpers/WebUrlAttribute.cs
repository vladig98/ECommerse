namespace ECommerce.Catalog.Helpers;

// [Url] only checks how the text starts, so it accepts "https://" and "https://not a url"
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class WebUrlAttribute() : ValidationAttribute("The {0} field must be a full http or https URL.")
{
    public override bool IsValid(object? value)
    {
        return value is not string url ||
            (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
    }
}
