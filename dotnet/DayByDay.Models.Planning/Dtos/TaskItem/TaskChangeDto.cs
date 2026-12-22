namespace DayByDay.Models.Planning.Dtos.TaskItem;

// A task that changed after a given instant.
public sealed record TaskChangeDto(
    string Id,
    string ListId,
    string Title,
    bool Completed,
    bool Deleted,
    DateTimeOffset UpdatedUtc,
    DateTimeOffset? CompletedUtc,
    DateTimeOffset? CreatedUtc = null
);
