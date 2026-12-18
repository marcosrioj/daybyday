namespace DayByDay.Models.Knowledge.Dtos.Question;

public sealed record QuestionUpdateRequestDto(string Question, string? Answer, string[] Tags, int Version);
