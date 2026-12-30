namespace DayByDay.Messages.Common.Persistence.Entities;

// A line in the bell: a task or event that a message made, or a message that waits for a decision. It holds no title, because
// the record says it.
public sealed class NotificationEntry
{
    public const string Record = "record";
    public const string Decision = "decision";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Kind { get; init; }
    public string? ItemKind { get; init; }
    public string? ItemId { get; init; }
    public string? ListId { get; init; }
    public Guid? MessageId { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? ReadUtc { get; set; }
}
