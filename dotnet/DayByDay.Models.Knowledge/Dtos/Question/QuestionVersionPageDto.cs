namespace DayByDay.Models.Knowledge.Dtos.Question;

public sealed record QuestionVersionPageDto(QuestionVersionDto[] Versions, bool HasMore);
