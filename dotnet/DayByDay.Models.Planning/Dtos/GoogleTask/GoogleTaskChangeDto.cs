namespace DayByDay.Models.Planning.Dtos.GoogleTask;

// A task Google reports as changed after a given instant. A deleted task keeps only the fields Google still holds.
public sealed record GoogleTaskChangeDto(
    string Id,
    string ListId,
    string Title,
    bool Completed,
    bool Deleted,
    DateTimeOffset UpdatedUtc,
    DateTimeOffset? CompletedUtc,
    DateTimeOffset? CreatedUtc = null
);
