namespace DayByDay.Models.Planning.Dtos.TaskItem;

public sealed record TaskBatchErrorDto(
    string Code,
    string Message,
    IReadOnlyDictionary<string, object?>? Details = null
);
