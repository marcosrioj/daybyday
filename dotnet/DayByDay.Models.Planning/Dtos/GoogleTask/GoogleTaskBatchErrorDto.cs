namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskBatchErrorDto(
    string Code,
    string Message,
    IReadOnlyDictionary<string, object?>? Details = null
);
