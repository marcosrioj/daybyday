namespace DayByDay.Messages.Common.Persistence.Entities;

// The reminder that a user asked for on one task, event or occurrence. The time comes from the record each time it is
// checked. Round grows with each message, so one round is sent once.
public sealed class ReminderEntry
{
    public const string Active = "active";
    public const string Ended = "ended";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }

    // How it reaches the user. For email it goes from this mailbox to itself.
    public required string Channel { get; init; }
    public Guid? MailboxId { get; set; }
    public required string ItemKind { get; init; }
    public required string ItemId { get; init; }

    // Null follows the user's settings.
    public int? LeadMinutes { get; set; }
    public required string State { get; set; }
    public string? Reason { get; set; }
    public int Round { get; set; }
    public DateTimeOffset? DueUtc { get; set; }

    // The instant of the record that the last message was about, so that it is not announced again.
    public DateTimeOffset? AnnouncedUtc { get; set; }
    public DateTimeOffset? SnoozedUtc { get; set; }
    public Guid? MessageId { get; set; }
    public DateTimeOffset CheckUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
