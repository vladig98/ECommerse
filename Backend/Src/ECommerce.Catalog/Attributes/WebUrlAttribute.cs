using System.Text.RegularExpressions;

namespace ECommerce.Catalog.Attributes;

// [Url] only checks how the text starts, so it accepts "https://" and "https://not a url"
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class WebUrlAttribute() : ValidationAttribute("The {0} field must be a full http or https URL.")
{
    public override bool IsValid(object? value)
    {
        if (value is not string url)
        {
            return true;
        }

        // The database checks the same pattern. Comparing lengths rejects a line break at the end, which $ allows
        Match match = Regex.Match(url, Constants.WebUrlPattern, RegexOptions.IgnoreCase);

        return match.Success && match.Length == url.Length && Uri.TryCreate(url, UriKind.Absolute, out _);
    }
}
