using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEvents;

internal sealed class GetEventsQueryHandler(EventStore store)
    : IRequestHandler<GetEventsQuery, CalendarPageDto>
{
    public async Task<CalendarPageDto> Handle(GetEventsQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var items = await store.Window(db, query.From, query.To, query.Zone, ct);
        return new(await store.Dtos(db, items, ct));
    }
}
