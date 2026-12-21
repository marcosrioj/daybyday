namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarQueryDto(
    DateOnly From,
    DateOnly To,
    string Zone,
    string? Search = null,
    int Offset = 0,
    int Limit = 50
);
