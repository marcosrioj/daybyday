namespace DayByDay.Models.Knowledge.Dtos.Question;

public sealed record QuestionPageDto(QuestionDto[] Items, bool HasMore, int Total);
