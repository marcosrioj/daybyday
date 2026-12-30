namespace DayByDay.Messages.Common.Persistence.Entities;

// One user, one channel and the account it runs on: the assigned service number, or the mailbox and its thread. A text
// conversation has at most one participant and the task, event or occurrence with which it began. The title and the time
// are a copy of what the messages were about. Facts is a digest of the time and the title, which tells whether they changed
// since. More of them can be linked to a conversation, as a LinkEntry each.
// A free conversation began with a text that was about none of them: somebody wrote to the service number first, or the user
// did. It has no item, no title and no facts. An email conversation has the subject as its title and takes the first record
// that is linked to it as its item. Its participant is the person with whom it began, everybody in it is a member, and it
// has none of them when only a system wrote.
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
    public required string Channel { get; init; }

    // Personal while nobody but the user is in it. A reminder that they pass on begins a conversation with another person.
    public required string Kind { get; set; }
    public Guid? ParticipantId { get; init; }

    // One of the two, for the channel. ThreadId is the thread in the mailbox.
    public Guid? AssignmentId { get; init; }
    public Guid? MailboxId { get; init; }
    public string? ThreadId { get; set; }
    public string? ItemKind { get; set; }
    public string? ItemId { get; set; }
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

    // The time of its latest message, which orders the list.
    public DateTimeOffset LastUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
