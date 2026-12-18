namespace DayByDay.Models.Planning.Dtos.TaskItem;

public sealed record TodayDto(DateOnly Date, int Pending, int Overdue, int Appointments, bool Truncated);
