namespace DayByDay.Models.Planning.Dtos.TaskItem;

public sealed record TodayDto(
    DateOnly Date,
    int? Pending,
    int? Overdue,
    bool Truncated,
    bool Available = true
);
