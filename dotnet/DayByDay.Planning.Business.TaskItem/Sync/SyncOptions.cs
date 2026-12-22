using DayByDay.Security.Common.Domain;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// The optional Google sync. The owner sets four variables in Admin (DAY_SYNC, DAY_SYNC_WEBHOOK, DAY_SYNC_POLL_MINUTES and
// DAY_SYNC_PARALLEL) and they are read every time, so a change applies at the next tick. A test can set a value directly.
public sealed class SyncOptions(IVariables? variables = null)
{
    private readonly IVariables source = variables ?? EnvironmentVariables.Default;
    private bool? enabled;
    private string? webhook;
    private bool webhookSet;
    private TimeSpan? pollInterval;
    private int? parallel;

    // Sync runs unless the owner turned it off. It does nothing for a user until that user connects Google.
    public bool Enabled
    {
        get => enabled ?? source.Flag(Variables.Sync);
        init => enabled = value;
    }

    // The public HTTPS address Google calls when the calendar changes. Without it the sync polls.
    public string? WebhookUrl
    {
        get =>
            webhookSet
                ? webhook
                : (source.Get(Variables.SyncWebhook) is { Length: > 0 } value ? value : null);
        init
        {
            webhook = value;
            webhookSet = true;
        }
    }

    // How often Google is read when nothing told the app that it changed. Google Tasks has no push at all.
    public TimeSpan PollInterval
    {
        get => pollInterval ?? TimeSpan.FromMinutes(source.Count(Variables.SyncPollMinutes));
        init => pollInterval = value;
    }

    // How many users the worker syncs at the same time (1 to 32). One keeps the order: the owner, then each member in turn.
    // Each user runs in a scope of their own and one failure never stops the others. The Google client and its quota
    // stay shared by every user.
    public int Parallel
    {
        get => parallel ?? source.Count(Variables.SyncParallel);
        init => parallel = value;
    }

    // How many records one run pushes, so a long backlog never holds the connection for minutes.
    public int PushBatch { get; init; } = 200;
}
