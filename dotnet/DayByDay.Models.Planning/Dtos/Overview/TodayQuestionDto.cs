namespace DayByDay.Models.Planning.Dtos.Overview;

public sealed record TodayQuestionDto(Guid Id, string Question, DateTimeOffset UpdatedUtc);
