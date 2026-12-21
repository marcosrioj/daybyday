using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetEventCompletion;

internal sealed class SetEventCompletionCommandHandler(EventStore store)
    : IRequestHandler<SetEventCompletionCommand, string>
{
    public Task<string> Handle(SetEventCompletionCommand request, CancellationToken ct) =>
        store.SetCompletion(request.Id, request.Request, ct);
}
