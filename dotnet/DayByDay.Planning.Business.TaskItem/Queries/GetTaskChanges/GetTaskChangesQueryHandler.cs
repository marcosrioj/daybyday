using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskChanges;

internal sealed class GetTaskChangesQueryHandler(TaskStore store)
    : IRequestHandler<GetTaskChangesQuery, TaskChangePageDto>
{
    public Task<TaskChangePageDto> Handle(GetTaskChangesQuery request, CancellationToken ct) =>
        store.Changes(request.SinceUtc, ct);
}
