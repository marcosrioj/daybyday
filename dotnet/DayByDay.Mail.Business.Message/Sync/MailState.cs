namespace DayByDay.Mail.Business.Message.Sync;

// A user's triage settings and the position in their mailbox. Message content is never stored here.
internal sealed record MailState
{
    public const string DefaultZone = "America/Vancouver";
    public const int HandledLimit = 500;
    public const int FailureLimit = 20;

    public bool TriageEnabled { get; init; }
    public string? TaskListId { get; init; }
    public string Zone { get; init; } = DefaultZone;
    public string? WatchProvider { get; init; }
    public string? WatchEmail { get; init; }

    // Everything up to Position was reviewed. Resume is set while a window that did not finish waits for the rest.
    public string? Position { get; init; }
    public string? Resume { get; init; }
    public DateTimeOffset? WatchExpiresUtc { get; init; }
    public string[] Handled { get; init; } = [];
    public DateTimeOffset? LastSyncUtc { get; init; }
    public int LastChecked { get; init; }

    // Of the reviewed messages, those the filters skipped before OpenAI and those the model ignored.
    public int LastSkipped { get; init; }
    public int LastIgnored { get; init; }
    public int LastCreated { get; init; }
    public int LastFailed { get; init; }
    public string? LastError { get; init; }

    // Newest first. Only the message ID, time and stable code, never message content.
    public MailFailure[] Failures { get; init; } = [];

    public bool Watches(string provider, string email) =>
        WatchProvider == provider && string.Equals(WatchEmail, email, StringComparison.OrdinalIgnoreCase);

    public MailState Remember(string id) =>
        this with
        {
            Handled = Handled.Append(id).TakeLast(HandledLimit).ToArray(),
        };

    public MailState Fail(string id, DateTimeOffset failedUtc, string code) =>
        this with
        {
            Failures = Failures.Prepend(new MailFailure(id, failedUtc, code)).Take(FailureLimit).ToArray(),
        };
}

internal sealed record MailFailure(string MessageId, DateTimeOffset FailedUtc, string Code);
