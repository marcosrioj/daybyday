namespace DayByDay.Sms.Common.Persistence.Entities;

// One user, at most one participant, one number and the task, event or occurrence with which it began. The title and the time
// are a copy of what the messages were about. Facts is a digest of the time and the title, which tells whether they changed
// since. More of them can be linked to a conversation, as a LinkEntry each.
// A free conversation began with a text that was about none of them: somebody wrote to the service number first, or the user
// did. It has no item, no title and no facts.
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
    public string? ItemKind { get; init; }
    public string? ItemId { get; init; }
    public required string Title { get; set; }
    public DateTimeOffset? StartUtc { get; set; }
    public DateOnly? ItemDate { get; set; }
    public required string Facts { get; set; }
    public required string State { get; set; }
    public DateTimeOffset? ConfirmedUtc { get; set; }

    // When the first message of the user was accepted, or when the other person wrote first. Before that the next message
    // still invites.
    public DateTimeOffset? IntroducedUtc { get; set; }
    public bool NeedsReview { get; set; }
    public int Unread { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
