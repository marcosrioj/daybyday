namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarQueryPageDto(CalendarEventDto[] Events, bool HasMore, int Total = 0);
