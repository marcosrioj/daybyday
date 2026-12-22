namespace DayByDay.Models.Knowledge.Dtos.Question;

public sealed record QuestionDto(
    Guid Id,
    string Question,
    string? Answer,
    string[] Tags,
    int Version,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    string Source,
    Guid[]? TagIds = null,
    string? Agent = null
);
