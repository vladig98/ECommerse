namespace ECommerce.Catalog.Helpers;

public static class Constants
{
    public const int CategoryNameMaxLength = 100;
    public const int CategorySlugMaxLength = 120;
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*$";

    public const int DeadLetterSourceMaxLength = 100;
    public const int DeadLetterEventTypeMaxLength = 255;

    public const int EventMessageKeyMaxLength = 256;
    public const int EventMessageEventTypeMaxLength = 128;

    public const int ProductTitleMaxLength = 200;
    public const int ProductSlugMaxLength = 220;
    public const int ProductDescriptionMaxLength = 2000;
    public const int ProductBrandNameMaxLength = 100;

    public const int ProductMediaUrlMaxLength = 2048;

    // Used by both .NET and PostgreSQL, so keep to syntax that works in both
    public const string WebUrlPattern = @"^https?://[^\s/?#]+([/?#]\S*)?$";

    public const int ProductMediaAltTextMaxLength = 255;
    public const int ProductMediaMinDisplayOrder = 0;

    public const int ProductVariantSkuMaxLength = 50;
    public const int ProductVariantGtinMaxLength = 14;
    public const double ProductVariantMinPrice = 0.01;
    public const double ProductVariantMaxPrice = 1_000_000;

    public const int VariantAttributeNameMaxLength = 50;
    public const int VariantAttributeValueMaxLength = 100;

    public const int DecimalPrecision = 18;
    public const int DecimalScale = 2;

    public const int PageMaxSize = 1000;

    public const string KafkaEventIdKey = "eventId";
}
