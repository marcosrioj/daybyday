namespace DayByDay.Models.Planning.Dtos.Planner;

// Counts before and after one import from Google. Running the import again changes only what Google changed.
public sealed record ImportReportDto(
    bool Connected,
    ImportCountsDto Before,
    ImportCountsDto Google,
    ImportCountsDto After,
    int Created,
    int Updated,
    int Unchanged,
    int Skipped,
    string[] Notes
);
