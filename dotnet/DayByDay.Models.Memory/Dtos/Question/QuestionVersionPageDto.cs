namespace DayByDay.Models.Memory.Dtos.Question;

public sealed record QuestionVersionPageDto(QuestionVersionDto[] Versions, bool HasMore);
