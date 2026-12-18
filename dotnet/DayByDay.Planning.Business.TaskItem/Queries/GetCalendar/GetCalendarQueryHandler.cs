using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetCalendar;

internal sealed class GetCalendarQueryHandler(GoogleCalendar calendar)
    : IRequestHandler<GetCalendarQuery, CalendarPageDto>
{
    public Task<CalendarPageDto> Handle(GetCalendarQuery request, CancellationToken ct) =>
        calendar.List(request.From, request.To, request.Zone, ct);
}
