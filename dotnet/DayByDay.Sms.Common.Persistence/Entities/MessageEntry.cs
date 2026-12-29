namespace DayByDay.Sms.Common.Persistence.Entities;

// One message on one leg. Conversation is null for a message that could not be tied to one with certainty.
public sealed class MessageEntry
{
    public const string In = "in";
    public const string Out = "out";
    public const string Owner = "owner";
    public const string Participant = "participant";

    public const string Reminder = "reminder";
    public const string Invitation = "invitation";
    public const string Text = "text";
    public const string Reply = "reply";
    public const string Notification = "notification";
    public const string OptOut = "opt_out";
    public const string OptIn = "opt_in";
    public const string Help = "help";
    public const string Done = "done";
    public const string Snooze = "snooze";
    public const string Confirm = "confirm";

    // What another person wrote, what the owner wrote that answers nothing, a text that nothing was done with, and what a
    // text of the owner did.
    public const string Answer = "answer";
    public const string Note = "note";
    public const string Unmatched = "unmatched";
    public const string Result = "result";

    // What a message did in the planner. OpenAI adds a task or an event, or finds the one that the message is about. A change
    // of one that exists is only suggested, and the user applies or dismisses it.
    public const string Created = "created";
    public const string Linked = "linked";
    public const string Suggested = "suggested";
    public const string Applied = "applied";
    public const string Dismissed = "dismissed";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid? ConversationId { get; init; }
    public Guid? ParticipantId { get; init; }

    // The receipt that this message came from. One receipt makes one message.
    public Guid? ReceiptId { get; init; }
    public required string Direction { get; init; }
    public required string Leg { get; init; }
    public required string Kind { get; set; }
    public required string Body { get; set; }
    public bool IncludeTitle { get; set; }
    public required string State { get; set; }
    public string? Reason { get; set; }
    public int Segments { get; set; }
    public required string Currency { get; set; }
    public long EstimateMicros { get; set; }
    public long? PriceMicros { get; set; }
    public required string Source { get; init; }
    public string? Agent { get; init; }
    public bool NeedsReview { get; set; }

    // One of the five above with its task or event, or null. Proposal is the change that OpenAI suggested, encrypted.
    public string? Effect { get; set; }
    public string? ItemKind { get; set; }
    public string? ItemId { get; set; }
    public string? Proposal { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public DateTimeOffset? AcceptedUtc { get; set; }
    public DateTimeOffset? DeliveredUtc { get; set; }
}
