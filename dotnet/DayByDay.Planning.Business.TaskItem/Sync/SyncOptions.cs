namespace DayByDay.Planning.Business.TaskItem.Sync;

// The optional Google sync is off until the owner turns it on. Nothing runs in the background without it.
public sealed class SyncOptions
{
    public bool Enabled { get; init; }

    // The public HTTPS address Google calls when the calendar changes. Without it the sync polls.
    public string? WebhookUrl { get; init; }

    // How often Google is read when nothing told the app that it changed. Google Tasks has no push at all.
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(15);

    // How many records one run pushes, so a long backlog never holds the connection for minutes.
    public int PushBatch { get; init; } = 200;
}
