namespace DayByDay.Models.Planning.Dtos.Planner;

// A record changed in this app and in Google since they last matched. Nothing was overwritten. Local holds the record
// as saved here. Google holds the version found at Google, or null when it was deleted there or could not be read.
public sealed record SyncConflictDto(
    string Kind,
    string Id,
    string Title,
    string Reason,
    DateTimeOffset DetectedUtc,
    System.Text.Json.JsonElement? Local,
    System.Text.Json.JsonElement? Google
);
