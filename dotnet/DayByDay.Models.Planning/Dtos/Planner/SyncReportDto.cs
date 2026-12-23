namespace DayByDay.Models.Planning.Dtos.Planner;

// What one run of the sync did. Pulled counts come from the shared import.
public sealed record SyncReportDto(
    bool Connected,
    int Created,
    int Updated,
    int Unchanged,
    int Skipped,
    int Pushed,
    int Retrying,
    int Conflicts,
    int Truncated,
    string[] Notes
);
