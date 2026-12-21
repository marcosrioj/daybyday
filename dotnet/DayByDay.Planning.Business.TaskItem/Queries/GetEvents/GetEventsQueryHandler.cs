using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEvents;

internal sealed class GetEventsQueryHandler(EventStore store)
    : IRequestHandler<GetEventsQuery, CalendarPageDto>
{
    public Task<CalendarPageDto> Handle(GetEventsQuery request, CancellationToken ct) =>
        store.List(request.From, request.To, request.Zone, ct);
}
