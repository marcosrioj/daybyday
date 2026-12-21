using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetCalendarChanges;

internal sealed class GetCalendarChangesQueryHandler(GoogleCalendar calendar)
    : IRequestHandler<GetCalendarChangesQuery, CalendarChangePageDto>
{
    public Task<CalendarChangePageDto> Handle(GetCalendarChangesQuery request, CancellationToken ct) =>
        calendar.Changes(request.SinceUtc, ct);
}
