namespace DayByDay.Models.Planning.Dtos.Planner;

// A record changed in this app and at its provider since they last matched. Nothing was overwritten. Local holds the
// record as saved here. Remote holds the provider's version, or null when it was deleted there or could not be read.
public sealed record SyncConflictDto(
    string Kind,
    string Id,
    string Title,
    string Reason,
    string Provider,
    DateTimeOffset DetectedUtc,
    System.Text.Json.JsonElement? Local,
    System.Text.Json.JsonElement? Remote
);
