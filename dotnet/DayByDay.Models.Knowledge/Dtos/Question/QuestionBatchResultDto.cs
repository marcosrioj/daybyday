namespace DayByDay.Models.Knowledge.Dtos.Question;

// One result per submitted item, in the same order. Version is the new revision after a successful write.
public sealed record QuestionBatchResultDto(
    int Index,
    Guid? Id,
    bool Ok,
    int? Version = null,
    QuestionBatchErrorDto? Error = null
);
