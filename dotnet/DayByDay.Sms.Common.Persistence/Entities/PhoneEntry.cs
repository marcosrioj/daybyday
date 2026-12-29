namespace DayByDay.Sms.Common.Persistence.Entities;

// The phone that a user proved to hold, with what they agreed to receive on it. The number and the sender name are
// encrypted with the key of the user, and Digest finds the phone when it writes. One phone of a user is not revoked.
public sealed class PhoneEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Provider { get; init; }
    public required string Number { get; set; }
    public required string Digest { get; init; }
    public required string SenderName { get; set; }
    public required string Zone { get; set; }

    // Minutes after midnight in Zone. The two are equal when there are no quiet hours.
    public int QuietFrom { get; set; }
    public int QuietTo { get; set; }

    // The minute of the day that stands for a date without a time.
    public int DayMinute { get; set; }
    public int LeadMinutes { get; set; }
    public bool Reminders { get; set; }
    public bool Commands { get; set; }
    public bool Forwarding { get; set; }
    public bool Previews { get; set; }

    // OpenAI reads the replies to this number that hold a person's own words. It is no consent to a message.
    public bool Reading { get; set; }

    // OpenAI also adds tasks and events from texts to this number and links the texts to those that exist. No consent either.
    public bool Sorting { get; set; }
    public DateTimeOffset? PausedUtc { get; set; }
    public DateTimeOffset VerifiedUtc { get; init; }
    public DateTimeOffset? RevokedUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
