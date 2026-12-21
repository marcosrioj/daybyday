using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncStatus;

internal sealed class GetSyncStatusQueryHandler(
    ImportStore store,
    IGoogleCalendarCredentials credentials,
    Sync.SyncOptions options
) : IRequestHandler<GetSyncStatusQuery, SyncStatusDto>
{
    public async Task<SyncStatusDto> Handle(GetSyncStatusQuery request, CancellationToken ct) =>
        (await store.Status(await credentials.GetAccessToken(ct) != null, ct)) with
        {
            SyncEnabled = options.Enabled,
        };
}
