using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteGoogleTask;

internal sealed class DeleteGoogleTaskCommandHandler(GoogleTasks tasks)
    : IRequestHandler<DeleteGoogleTaskCommand, bool>
{
    public Task<bool> Handle(DeleteGoogleTaskCommand request, CancellationToken ct) =>
        tasks.Delete(request.Id, request.ListId, request.Etag, ct);
}
