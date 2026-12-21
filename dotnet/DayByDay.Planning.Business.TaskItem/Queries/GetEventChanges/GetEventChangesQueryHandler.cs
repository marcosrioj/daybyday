using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEventChanges;

internal sealed class GetEventChangesQueryHandler(EventStore store)
    : IRequestHandler<GetEventChangesQuery, CalendarChangePageDto>
{
    public Task<CalendarChangePageDto> Handle(GetEventChangesQuery request, CancellationToken ct) =>
        store.Changes(request.SinceUtc, ct);
}
