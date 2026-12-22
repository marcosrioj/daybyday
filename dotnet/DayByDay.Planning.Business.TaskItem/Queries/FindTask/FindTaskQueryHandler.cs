using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.FindTask;

internal sealed class FindTaskQueryHandler(TaskStore store) : IRequestHandler<FindTaskQuery, TaskDto>
{
    public Task<TaskDto> Handle(FindTaskQuery request, CancellationToken ct) => store.Find(request.Id, ct);
}
