namespace DayByDay.Models.Planning.Dtos.Planner;

// One step in the history of a task, event or question. Fields lists the names that changed in that step. Records counts
// what its operation changed, all of which an undo takes back together.
public sealed record RecordVersionDto(
    string Id,
    string Kind,
    string RecordId,
    int Version,
    string Operation,
    string OperationId,
    string Source,
    DateTimeOffset CreatedUtc,
    bool Undone,
    string[] Fields,
    int Records,
    string? Agent = null
);
