using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteEvent;

internal sealed class DeleteEventCommandHandler(EventStore store) : IRequestHandler<DeleteEventCommand, bool>
{
    public Task<bool> Handle(DeleteEventCommand request, CancellationToken ct) =>
        store.Delete(request.Id, request.Etag, ct);
}
