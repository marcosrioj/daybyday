namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarQueryPageDto(
    bool Connected,
    CalendarEventDto[] Events,
    bool HasMore,
    int Total = 0
);
