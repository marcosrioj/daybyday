namespace DayByDay.Models.Planning.Dtos.TaskItem;

public sealed record TaskOccurrencePageDto(TaskOccurrenceDto[] Occurrences, bool HasMore = false);
