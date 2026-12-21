namespace DayByDay.Models.Planning.Dtos.GoogleTask;

// One result per submitted item, in the same order. Etag is set for an update. A create returns only the new ID.
public sealed record GoogleTaskBatchResultDto(
    int Index,
    string? Id,
    bool Ok,
    string? Etag = null,
    GoogleTaskBatchErrorDto? Error = null
);
