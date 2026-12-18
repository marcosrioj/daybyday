using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateGoogleTask;

internal sealed class UpdateGoogleTaskCommandHandler(GoogleTasks tasks)
    : IRequestHandler<UpdateGoogleTaskCommand, string>
{
    public Task<string> Handle(UpdateGoogleTaskCommand request, CancellationToken ct) =>
        tasks.Update(request.Id, request.Request, ct);
}
