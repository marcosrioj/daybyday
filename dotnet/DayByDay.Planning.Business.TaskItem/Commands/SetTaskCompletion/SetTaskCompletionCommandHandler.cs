using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetTaskCompletion;

internal sealed class SetTaskCompletionCommandHandler(TaskStore store)
    : IRequestHandler<SetTaskCompletionCommand, string>
{
    public Task<string> Handle(SetTaskCompletionCommand request, CancellationToken ct) =>
        store.SetCompletion(request.Id, request.Request, false, null, ct);
}
