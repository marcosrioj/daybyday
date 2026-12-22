namespace DayByDay.Models.Planning.Dtos.TaskItem;

// One date that a repeating task falls on. The ID is the task's own.
public sealed record TaskOccurrenceDto(
    string Id,
    string ListId,
    string Title,
    DateOnly ScheduledDate,
    string Recurrence
);
