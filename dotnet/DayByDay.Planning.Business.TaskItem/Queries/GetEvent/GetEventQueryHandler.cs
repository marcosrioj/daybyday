using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEvent;

internal sealed class GetEventQueryHandler(EventStore store)
    : IRequestHandler<GetEventQuery, CalendarEventDto>
{
    public Task<CalendarEventDto> Handle(GetEventQuery request, CancellationToken ct) =>
        store.Get(request.Id, ct);
}
