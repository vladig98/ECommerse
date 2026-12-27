namespace ECommerce.Catalog.Models;

public class DeadLetterMessage : BaseModel
{
    public Guid? OriginalMessageId { get; set; }

    public required string Source { get; set; }

    public string? Key { get; set; }

    public required string EventType { get; set; }

    public required string Payload { get; set; }

    public required string ErrorReason { get; set; }

    public DateTime FailedAt { get; set; }
}
