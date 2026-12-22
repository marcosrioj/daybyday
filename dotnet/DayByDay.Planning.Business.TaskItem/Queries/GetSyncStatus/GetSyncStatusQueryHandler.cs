using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncStatus;

internal sealed class GetSyncStatusQueryHandler(
    ImportStore store,
    IEnumerable<IPlanningProvider> providers,
    SyncOptions options
) : IRequestHandler<GetSyncStatusQuery, SyncStatusDto>
{
    public async Task<SyncStatusDto> Handle(GetSyncStatusQuery request, CancellationToken ct) =>
        (await store.Status(providers.Any(provider => provider.Account != null), ct)) with
        {
            SyncEnabled = options.Enabled,
        };
}
