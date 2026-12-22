namespace DayByDay.Planning.Business.TaskItem.Sync;

// The optional Google sync is off until the owner turns it on. Nothing runs in the background without it.
public sealed class SyncOptions
{
    public bool Enabled { get; init; }

    // The public HTTPS address Google calls when the calendar changes. Without it the sync polls.
    public string? WebhookUrl { get; init; }

    // How often Google is read when nothing told the app that it changed. Google Tasks has no push at all.
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(15);

    // How many users the worker syncs at the same time (DAY_SYNC_PARALLEL, 1 to 32). One keeps today's order: the owner,
    // then each member in turn. Each user runs in a scope of their own and one failure never stops the others. The
    // Google client and its quota stay shared by every user.
    public int Parallel { get; init; } = 4;

    // How many records one run pushes, so a long backlog never holds the connection for minutes.
    public int PushBatch { get; init; } = 200;
}
