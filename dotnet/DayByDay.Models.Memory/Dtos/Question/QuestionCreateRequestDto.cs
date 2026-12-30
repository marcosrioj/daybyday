namespace DayByDay.Models.Memory.Dtos.Question;

public sealed record QuestionCreateRequestDto(string Question, string? Answer, string[] Tags);
