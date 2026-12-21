using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTask;

internal sealed class UpdateTaskCommandHandler(TaskStore store) : IRequestHandler<UpdateTaskCommand, string>
{
    public Task<string> Handle(UpdateTaskCommand request, CancellationToken ct) =>
        store.UpdateId(request.Id, request.Request, ct);
}
