namespace DayByDay.Models.Planning.Dtos.Planner;

// Counts per sync state for tasks and events. Local records without a Google counterpart are valid. The last fields
// describe the optional sync engine: how many records wait for a retry, how many were pushed with a shortened
// description, when the next retry is due, the last failure code and when Google was last read. OverLimitTasks and
// OverLimitEvents count the Google records that the last pull did not copy because a member reached their limit.
public sealed record SyncStatusDto(
    bool GoogleConnected,
    DateTimeOffset? LastSyncedUtc,
    int Synced,
    int PendingPush,
    int PendingPull,
    int Conflict,
    int LocalOnly,
    bool SyncEnabled = false,
    int Retrying = 0,
    int Truncated = 0,
    DateTimeOffset? NextAttemptUtc = null,
    string? LastError = null,
    DateTimeOffset? LastPullUtc = null,
    int OverLimitTasks = 0,
    int OverLimitEvents = 0
);
