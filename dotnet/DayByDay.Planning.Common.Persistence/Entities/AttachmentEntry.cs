namespace DayByDay.Planning.Common.Persistence.Entities;

// A file attached to a task, an event or a question. OwnerKind is task, event or question. The bytes live in the object
// store under StorageKey. A row written before the store existed still holds them in Content until an owner moves it.
// Exactly one of the two is set.
public sealed class AttachmentEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string OwnerKind { get; init; }
    public Guid OwnerId { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long SizeBytes { get; init; }
    public required string Sha256 { get; init; }
    public string? StorageKey { get; init; }
    public byte[]? Content { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
}
