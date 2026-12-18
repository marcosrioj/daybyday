namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarPageDto(bool Connected, CalendarEventDto[] Events);
