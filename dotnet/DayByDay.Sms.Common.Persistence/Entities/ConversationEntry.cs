namespace DayByDay.Sms.Common.Persistence.Entities;

// One user, at most one participant, one number and exactly one task, event or occurrence. The title and the time are a copy
// of what the messages were about. Facts is a digest of the time and the title, so a code can tell whether they changed.
public sealed class ConversationEntry
{
    public const string Personal = "personal";
    public const string Guest = "guest";
    public const string Open = "open";
    public const string Closed = "closed";
    public const string Task = "task";
    public const string Event = "event";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Kind { get; init; }
    public Guid? ParticipantId { get; init; }
    public Guid AssignmentId { get; init; }
    public required string ItemKind { get; init; }
    public required string ItemId { get; init; }
    public required string Title { get; set; }
    public DateTimeOffset? StartUtc { get; set; }
    public DateOnly? ItemDate { get; set; }
    public required string ItemVersion { get; set; }
    public required string Facts { get; set; }
    public required string State { get; set; }
    public DateTimeOffset? ConfirmedUtc { get; set; }

    // When the first message with the sender and the opt-out words was accepted. Until then every message carries them.
    public DateTimeOffset? IntroducedUtc { get; set; }
    public bool NeedsReview { get; set; }
    public int Unread { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
