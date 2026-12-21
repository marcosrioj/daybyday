using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchEvents;

internal sealed class SearchEventsQueryHandler(EventStore store)
    : IRequestHandler<SearchEventsQuery, CalendarQueryPageDto>
{
    public Task<CalendarQueryPageDto> Handle(SearchEventsQuery request, CancellationToken ct) =>
        store.Search(request.Filter, ct);
}
