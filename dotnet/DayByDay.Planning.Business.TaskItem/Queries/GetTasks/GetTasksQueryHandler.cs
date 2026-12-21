using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTasks;

internal sealed class GetTasksQueryHandler(TaskStore store)
    : IRequestHandler<GetTasksQuery, GoogleTaskPageDto>
{
    public Task<GoogleTaskPageDto> Handle(GetTasksQuery request, CancellationToken ct) => store.List(ct);
}
