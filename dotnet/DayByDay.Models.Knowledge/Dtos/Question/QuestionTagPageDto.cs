namespace DayByDay.Models.Knowledge.Dtos.Question;

public sealed record QuestionTagPageDto(QuestionTagDto[] Items, bool HasMore, int Total);
