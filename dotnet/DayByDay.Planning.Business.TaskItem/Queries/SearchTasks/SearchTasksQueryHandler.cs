using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchTasks;

internal sealed class SearchTasksQueryHandler(TaskStore store)
    : IRequestHandler<SearchTasksQuery, GoogleTaskQueryPageDto>
{
    public Task<GoogleTaskQueryPageDto> Handle(SearchTasksQuery request, CancellationToken ct) =>
        store.Search(request.Filter, ct);
}
