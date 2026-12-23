using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchEvents;

// One page of the events in a span of days that hold the search text.
internal sealed class SearchEventsQueryHandler(EventStore store)
    : IRequestHandler<SearchEventsQuery, CalendarQueryPageDto>
{
    public async Task<CalendarQueryPageDto> Handle(SearchEventsQuery query, CancellationToken ct)
    {
        var filter = query.Filter;
        TaskFilter.Page(filter.Offset, filter.Limit);
        if (filter.Search is { Length: > PlanningText.MaxSearch })
        {
            throw TaskFilter.Invalid("search", $"Use at most {PlanningText.MaxSearch} characters.");
        }
        await using var db = await store.Open(ct);
        var items = await store.Window(db, filter.From, filter.To, filter.Zone, ct);
        var search = string.IsNullOrWhiteSpace(filter.Search)
            ? null
            : PlanningText.Fold(filter.Search.Trim());
        var rows = items
            .Where(item =>
                search == null
                || PlanningText.Matches(search, item.Row.Title, item.Row.Description, item.Row.Location)
            )
            .ToArray();
        var page = rows.Skip(filter.Offset).Take(filter.Limit).ToArray();
        return new(await store.Dtos(db, page, ct), rows.Length - filter.Offset > filter.Limit, rows.Length);
    }
}
