using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncConflicts;

internal sealed class GetSyncConflictsQueryHandler(SyncEngine engine)
    : IRequestHandler<GetSyncConflictsQuery, SyncConflictPageDto>
{
    public async Task<SyncConflictPageDto> Handle(GetSyncConflictsQuery request, CancellationToken ct) =>
        new(await engine.Conflicts(ct));
}
