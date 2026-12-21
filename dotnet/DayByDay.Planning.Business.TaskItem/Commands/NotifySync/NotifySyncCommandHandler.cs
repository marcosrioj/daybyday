using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.NotifySync;

internal sealed class NotifySyncCommandHandler(SyncEngine engine) : IRequestHandler<NotifySyncCommand, bool>
{
    public Task<bool> Handle(NotifySyncCommand request, CancellationToken ct) =>
        engine.Notify(request.ChannelId, request.Token, request.State, ct);
}
