using DayByDay.Models.Planning.Dtos.Calendar;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface ICalendarService
{
    Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct);
    Task<CalendarEventDto> Get(string id, CancellationToken ct);
    Task<string> Create(CalendarCreateRequestDto request, CancellationToken ct);
    Task<string> Update(string id, CalendarUpdateRequestDto request, CancellationToken ct);
    Task<string> SetCompletion(string id, CalendarCompletionRequestDto request, CancellationToken ct);
    Task<bool> Delete(string id, string etag, CancellationToken ct);
}
