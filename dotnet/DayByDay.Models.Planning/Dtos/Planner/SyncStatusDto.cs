namespace DayByDay.Models.Planning.Dtos.Planner;

// Counts per sync state for tasks and events. Local records without a Google counterpart are valid.
public sealed record SyncStatusDto(
    bool GoogleConnected,
    DateTimeOffset? LastSyncedUtc,
    int Synced,
    int PendingPush,
    int PendingPull,
    int Conflict,
    int LocalOnly
);
