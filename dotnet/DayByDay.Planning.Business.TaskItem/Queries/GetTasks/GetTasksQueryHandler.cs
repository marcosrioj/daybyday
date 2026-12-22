using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTasks;

internal sealed class GetTasksQueryHandler(TaskStore store) : IRequestHandler<GetTasksQuery, TaskPageDto>
{
    public Task<TaskPageDto> Handle(GetTasksQuery request, CancellationToken ct) => store.List(ct);
}
