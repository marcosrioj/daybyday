namespace DayByDay.Planning.Common.Persistence.Entities;

// A file attached to a task, an event or a question. OwnerKind is task, event or question. The bytes live in the object
// store under StorageKey.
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
    public required string StorageKey { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
}
