namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarChangePageDto(bool Connected, CalendarChangeDto[] Changes);
