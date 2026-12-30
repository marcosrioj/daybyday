namespace DayByDay.Messages.Common.Persistence.Entities;

// A file of an email. The file itself is in the mailbox, under the part that PartId names. Name is encrypted.
public sealed class AttachmentEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid MessageId { get; init; }
    public int Position { get; init; }
    public required string Name { get; set; }
    public required string ContentType { get; init; }
    public long SizeBytes { get; init; }
    public string? PartId { get; init; }
}
