using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEvent;

internal sealed class GetEventQueryHandler(EventStore store)
    : IRequestHandler<GetEventQuery, CalendarEventDto>
{
    public async Task<CalendarEventDto> Handle(GetEventQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var item = EventStore.Instance(await store.Resolve(db, query.Id, false, ct));
        return (await store.Dtos(db, [item], ct))[0];
    }
}
