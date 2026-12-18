namespace DayByDay.Models.Knowledge.Dtos.Question;

public sealed record QuestionCreateRequestDto(string Question, string? Answer, string[] Tags);
