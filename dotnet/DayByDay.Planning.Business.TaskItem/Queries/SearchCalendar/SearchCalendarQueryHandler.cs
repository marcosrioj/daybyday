using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchCalendar;

internal sealed class SearchCalendarQueryHandler(GoogleCalendar calendar)
    : IRequestHandler<SearchCalendarQuery, CalendarQueryPageDto>
{
    public async Task<CalendarQueryPageDto> Handle(SearchCalendarQuery request, CancellationToken ct)
    {
        var filter = request.Filter;
        if (filter.Offset < 0 || filter.Limit is < 1 or > 100)
        {
            throw new ApiErrorException("invalid_page");
        }
        if (filter.Search is { Length: > PlanningText.MaxSearch })
        {
            throw GoogleTaskFilter.Invalid("search", $"Use at most {PlanningText.MaxSearch} characters.");
        }
        var page = await calendar.List(filter.From, filter.To, filter.Zone, ct);
        var search = string.IsNullOrWhiteSpace(filter.Search)
            ? null
            : PlanningText.Fold(filter.Search.Trim());
        var rows = page
            .Events.Where(item =>
                search == null || PlanningText.Matches(search, item.Title, item.Description, item.Location)
            )
            .Skip(filter.Offset)
            .Take(filter.Limit + 1)
            .ToArray();
        return new(page.Connected, rows.Take(filter.Limit).ToArray(), rows.Length > filter.Limit);
    }
}
