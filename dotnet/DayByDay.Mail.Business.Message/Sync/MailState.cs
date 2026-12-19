namespace DayByDay.Mail.Business.Message.Sync;

// Owner settings and the Gmail history cursor. Message content is never stored here.
internal sealed record MailState
{
    public const string DefaultZone = "America/Vancouver";
    public const int HandledLimit = 500;

    public string? Topic { get; init; }
    public string? Subscription { get; init; }
    public string? ServiceAccount { get; init; }
    public bool TriageEnabled { get; init; }
    public string? TaskListId { get; init; }
    public string Zone { get; init; } = DefaultZone;
    public string? WatchEmail { get; init; }
    public ulong? HistoryId { get; init; }
    public DateTimeOffset? WatchExpiresUtc { get; init; }
    public string[] Handled { get; init; } = [];
    public DateTimeOffset? LastSyncUtc { get; init; }
    public int LastChecked { get; init; }
    public int LastCreated { get; init; }
    public int LastFailed { get; init; }
    public string? LastError { get; init; }

    public MailState Remember(string id) =>
        this with
        {
            Handled = Handled.Append(id).TakeLast(HandledLimit).ToArray(),
        };
}
