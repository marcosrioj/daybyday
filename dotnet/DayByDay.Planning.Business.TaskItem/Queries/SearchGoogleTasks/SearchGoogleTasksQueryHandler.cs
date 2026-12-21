using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchGoogleTasks;

internal sealed class SearchGoogleTasksQueryHandler(GoogleTasks tasks)
    : IRequestHandler<SearchGoogleTasksQuery, GoogleTaskQueryPageDto>
{
    public async Task<GoogleTaskQueryPageDto> Handle(SearchGoogleTasksQuery request, CancellationToken ct)
    {
        var filter = request.Filter;
        GoogleTaskFilter.Validate(filter);
        var page = await tasks.List(ct);
        // One extra row tells the caller whether another page exists.
        var rows = GoogleTaskFilter
            .Apply(page.Tasks, filter)
            .Skip(filter.Offset)
            .Take(filter.Limit + 1)
            .ToArray();
        var visible = rows.Take(filter.Limit);
        object[] result = GoogleTaskFilter.Summary(filter)
            ? visible.Select(task => (object)GoogleTaskFilter.ToSummary(task)).ToArray()
            : visible.Cast<object>().ToArray();
        return new(page.Connected, page.Lists, result, rows.Length > filter.Limit);
    }
}
