namespace DayByDay.Models.Knowledge.Dtos.Question;

public sealed record QuestionBatchErrorDto(
    string Code,
    string Message,
    IReadOnlyDictionary<string, object?>? Details = null
);
