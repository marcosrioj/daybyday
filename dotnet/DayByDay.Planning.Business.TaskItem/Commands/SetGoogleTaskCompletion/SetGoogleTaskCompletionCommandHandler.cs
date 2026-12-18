using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetGoogleTaskCompletion;

internal sealed class SetGoogleTaskCompletionCommandHandler(GoogleTasks tasks)
    : IRequestHandler<SetGoogleTaskCompletionCommand, string>
{
    public Task<string> Handle(SetGoogleTaskCompletionCommand request, CancellationToken ct) =>
        tasks.SetCompletion(request.Id, request.Request, ct);
}
