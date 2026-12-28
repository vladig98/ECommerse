namespace ECommerce.Catalog.Settings;

public class KafkaSettings
{
    [Required]
    public required string Server { get; init; }

    [Required]
    public required string Username { get; init; }

    [Required]
    public required string Password { get; init; }

    [Required]
    public required string SchemaRegistryUrl { get; init; }
}
