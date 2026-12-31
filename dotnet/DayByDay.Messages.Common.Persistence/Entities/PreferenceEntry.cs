namespace DayByDay.Messages.Common.Persistence.Entities;

// What a user chose for one scope: for all their messages, for one channel, or for one account of it. A null follows the
// wider scope. AccountId is the phone or the mailbox. An account does nothing with OpenAI before the user allowed it there.
public sealed class PreferenceEntry
{
    public const string Off = "off";
    public const string Review = "review";
    public const string Automatic = "automatic";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }

    // Empty for all channels.
    public required string Channel { get; init; }
    public Guid? AccountId { get; init; }

    public bool? Replies { get; set; }
    public bool? Matching { get; set; }
    public bool? Confirmations { get; set; }
    public bool? Actions { get; set; }
    public bool? Relay { get; set; }
    public bool? Sorting { get; set; }
    public string? Creation { get; set; }
    public bool? Linking { get; set; }
    public bool? Suggestions { get; set; }
    public bool? Notices { get; set; }

    // Only the personal scope sets how long an unlinked arrival stays after sorting.
    public int? UnlinkedKeepDays { get; set; }
    public string? TaskListId { get; set; }
    public string? Zone { get; set; }

    // While set, OpenAI is not asked in this scope, and the choices above stay as they are.
    public DateTimeOffset? PausedUtc { get; set; }

    // For an account only: when the user let OpenAI read its messages, and the notice they saw.
    public DateTimeOffset? AllowedUtc { get; set; }
    public string? AllowedNotice { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
