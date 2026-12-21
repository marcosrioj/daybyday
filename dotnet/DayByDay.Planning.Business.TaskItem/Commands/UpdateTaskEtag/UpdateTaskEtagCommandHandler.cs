using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTaskEtag;

internal sealed class UpdateTaskEtagCommandHandler(TaskStore store)
    : IRequestHandler<UpdateTaskEtagCommand, string>
{
    public Task<string> Handle(UpdateTaskEtagCommand request, CancellationToken ct) =>
        store.UpdateEtag(request.Id, request.Request, ct);
}
