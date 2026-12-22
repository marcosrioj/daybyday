namespace DayByDay.Models.Planning.Dtos.Planner;

// Counts before and after one import from the connected provider. Running it again changes only what changed there.
public sealed record ImportReportDto(
    bool Connected,
    ImportCountsDto Before,
    ImportCountsDto Remote,
    ImportCountsDto After,
    int Created,
    int Updated,
    int Unchanged,
    int Skipped,
    string[] Notes
);
