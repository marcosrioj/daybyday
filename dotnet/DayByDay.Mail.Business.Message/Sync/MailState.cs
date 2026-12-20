namespace DayByDay.Mail.Business.Message.Sync;

// Owner settings and the Gmail history cursor. Message content is never stored here.
internal sealed record MailState
{
    public const string DefaultZone = "America/Vancouver";
    public const int HandledLimit = 500;
    public const int FailureLimit = 20;

    public string? Topic { get; init; }
    public string? Subscription { get; init; }
    public string? ServiceAccount { get; init; }
    public bool TriageEnabled { get; init; }
    public string? TaskListId { get; init; }
    public string Zone { get; init; } = DefaultZone;
    public string? WatchEmail { get; init; }
    public ulong? HistoryId { get; init; }
    public MailProgress? Progress { get; init; }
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

    // Newest first. Only the Gmail message ID, time and stable code, never message content.
    public MailFailure[] Failures { get; init; } = [];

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

// A partial history window does not acknowledge the notification. Prefer a completed history
// record to a temporary page token. A single record can contain more than one batch of messages.
internal sealed record MailProgress(
    ulong Start,
    string? PageToken = null,
    string? NextMessage = null,
    bool EmptyPages = false
);
