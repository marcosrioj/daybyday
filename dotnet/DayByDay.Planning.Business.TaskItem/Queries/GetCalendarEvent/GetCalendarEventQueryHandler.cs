using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetCalendarEvent;

internal sealed class GetCalendarEventQueryHandler(GoogleCalendar calendar)
    : IRequestHandler<GetCalendarEventQuery, CalendarEventDto>
{
    public Task<CalendarEventDto> Handle(GetCalendarEventQuery request, CancellationToken ct) =>
        calendar.Get(request.Id, ct);
}
