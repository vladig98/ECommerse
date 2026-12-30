namespace ECommerce.Catalog.Events;

/// <summary>
/// The original content of a message that couldn't be read, so that it can still be repaired later.
/// </summary>
public sealed record class UnreadableMessage(byte[]? Value, string Error);
