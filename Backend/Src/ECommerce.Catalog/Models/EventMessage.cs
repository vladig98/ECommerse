namespace ECommerce.Catalog.Models;

public class EventMessage : BaseModel
{
    public required string Key { get; set; }

    public required string EventType { get; set; }

    public required string Value { get; set; }
}
