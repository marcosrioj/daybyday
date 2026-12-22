using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTask;

internal sealed class GetTaskQueryHandler(TaskStore store) : IRequestHandler<GetTaskQuery, TaskDto>
{
    public Task<TaskDto> Handle(GetTaskQuery request, CancellationToken ct) =>
        store.Get(request.Id, request.ListId, ct);
}
