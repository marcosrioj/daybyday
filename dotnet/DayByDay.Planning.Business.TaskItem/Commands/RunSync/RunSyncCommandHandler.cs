using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.RunSync;

internal sealed class RunSyncCommandHandler(SyncEngine engine) : IRequestHandler<RunSyncCommand, string>
{
    public async Task<string> Handle(RunSyncCommand request, CancellationToken ct) =>
        request.OnlyIfDue && !await engine.Due(ct) ? "null" : PlanningJson.Write(await engine.Run(ct));
}
