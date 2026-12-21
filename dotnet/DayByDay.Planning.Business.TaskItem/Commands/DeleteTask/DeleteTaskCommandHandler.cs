using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTask;

internal sealed class DeleteTaskCommandHandler(TaskStore store) : IRequestHandler<DeleteTaskCommand, bool>
{
    public Task<bool> Handle(DeleteTaskCommand request, CancellationToken ct) =>
        store.Delete(request.Id, request.ListId, request.Etag, ct);
}
