using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTask;

internal sealed class GetTaskQueryHandler(TaskStore store) : IRequestHandler<GetTaskQuery, GoogleTaskDto>
{
    public Task<GoogleTaskDto> Handle(GetTaskQuery request, CancellationToken ct) =>
        store.Get(request.Id, request.ListId, ct);
}
