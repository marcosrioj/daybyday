using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.RunSync;

// A run that the worker asks for while this user's run is already going is skipped, because that run is doing the
// work. A run the user asks for is refused with sync_busy instead of queued behind it.
internal sealed class RunSyncCommandHandler(SyncEngine engine, SyncRuns runs, ICurrentUser user)
    : IRequestHandler<RunSyncCommand, string>
{
    public async Task<string> Handle(RunSyncCommand request, CancellationToken ct)
    {
        using var lease = runs.TryEnter(user.UserId);
        if (lease == null)
        {
            return request.OnlyIfDue ? "null" : throw new ApiErrorException("sync_busy", 409);
        }
        return request.OnlyIfDue && !await engine.Due(ct) ? "null" : PlanningJson.Write(await engine.Run(ct));
    }
}
