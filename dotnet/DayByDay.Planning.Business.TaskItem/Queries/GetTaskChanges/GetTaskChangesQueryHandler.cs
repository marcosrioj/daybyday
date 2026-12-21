using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskChanges;

internal sealed class GetTaskChangesQueryHandler(TaskStore store)
    : IRequestHandler<GetTaskChangesQuery, GoogleTaskChangePageDto>
{
    public Task<GoogleTaskChangePageDto> Handle(GetTaskChangesQuery request, CancellationToken ct) =>
        store.Changes(request.SinceUtc, ct);
}
