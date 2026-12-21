using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.FindTask;

internal sealed class FindTaskQueryHandler(TaskStore store) : IRequestHandler<FindTaskQuery, GoogleTaskDto>
{
    public Task<GoogleTaskDto> Handle(FindTaskQuery request, CancellationToken ct) =>
        store.Find(request.Id, ct);
}
