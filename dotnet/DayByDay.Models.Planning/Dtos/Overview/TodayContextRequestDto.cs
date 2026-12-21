namespace DayByDay.Models.Planning.Dtos.Overview;

// Allowed uses tasks, events, questions and mail for what the caller may read.
public sealed record TodayContextRequestDto(string Zone, DateOnly? Date, string[] Allowed);
