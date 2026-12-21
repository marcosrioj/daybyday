using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateGoogleTaskEtag;

internal sealed class UpdateGoogleTaskEtagCommandHandler(GoogleTasks tasks)
    : IRequestHandler<UpdateGoogleTaskEtagCommand, string>
{
    public Task<string> Handle(UpdateGoogleTaskEtagCommand request, CancellationToken ct) =>
        tasks.UpdateEtag(request.Id, request.Request, ct);
}
