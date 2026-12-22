namespace DayByDay.Models.Knowledge.Dtos.Question;

// One step in the history of a question. Fields lists the names that changed in that step.
public sealed record QuestionVersionDto(
    Guid Id,
    Guid QuestionId,
    int Version,
    string Operation,
    Guid OperationId,
    string Source,
    DateTimeOffset CreatedUtc,
    bool Undone,
    string[] Fields,
    string? Agent = null
);
