using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchTasks;

internal sealed class SearchTasksQueryHandler(TaskStore store)
    : IRequestHandler<SearchTasksQuery, TaskQueryPageDto>
{
    public Task<TaskQueryPageDto> Handle(SearchTasksQuery request, CancellationToken ct) =>
        store.Search(request.Filter, ct);
}
