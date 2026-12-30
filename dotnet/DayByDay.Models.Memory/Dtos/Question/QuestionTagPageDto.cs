namespace DayByDay.Models.Memory.Dtos.Question;

public sealed record QuestionTagPageDto(QuestionTagDto[] Items, bool HasMore, int Total);
