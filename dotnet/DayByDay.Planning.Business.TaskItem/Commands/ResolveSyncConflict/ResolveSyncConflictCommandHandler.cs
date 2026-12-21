using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ResolveSyncConflict;

internal sealed class ResolveSyncConflictCommandHandler(SyncEngine engine)
    : IRequestHandler<ResolveSyncConflictCommand, bool>
{
    public Task<bool> Handle(ResolveSyncConflictCommand request, CancellationToken ct) =>
        engine.Resolve(request.Kind, request.Id, request.Keep, ct);
}
