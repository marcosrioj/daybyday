namespace DayByDay.Models.Memory.Dtos.Question;

public sealed record QuestionPageDto(QuestionDto[] Items, bool HasMore, int Total);
