using System.Globalization;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncStatus;

internal sealed class GetSyncStatusQueryHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    IEnumerable<IPlanningProvider> providers,
    SyncOptions options
) : IRequestHandler<GetSyncStatusQuery, SyncStatusDto>
{
    private Guid UserId => user.UserId;

    public async Task<SyncStatusDto> Handle(GetSyncStatusQuery query, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var tasks = await db
            .Tasks.AsNoTracking()
            .Where(row => row.UserId == UserId && row.DeletedUtc == null)
            .GroupBy(row => row.SyncState)
            .Select(group => new
            {
                State = group.Key,
                Count = group.Count(),
                Last = group.Max(row => row.LastSyncedUtc),
            })
            .ToArrayAsync(ct);
        var events = await db
            .Events.AsNoTracking()
            .Where(row => row.UserId == UserId && row.DeletedUtc == null)
            .GroupBy(row => row.SyncState)
            .Select(group => new
            {
                State = group.Key,
                Count = group.Count(),
                Last = group.Max(row => row.LastSyncedUtc),
            })
            .ToArrayAsync(ct);
        var all = tasks.Concat(events).ToArray();
        int Of(string state) => all.Where(row => row.State == state).Sum(row => row.Count);
        var waiting = await db
            .SyncQueue.AsNoTracking()
            .Where(row => row.UserId == UserId && row.State == SyncQueueEntry.Queued && row.Attempts > 0)
            .OrderBy(row => row.NextAttemptUtc)
            .Select(row => new { row.NextAttemptUtc, row.LastError })
            .ToArrayAsync(ct);
        var truncated =
            await db.Tasks.CountAsync(
                row => row.UserId == UserId && row.DeletedUtc == null && row.PushTruncated,
                ct
            )
            + await db.Events.CountAsync(
                row => row.UserId == UserId && row.DeletedUtc == null && row.PushTruncated,
                ct
            );
        var cursors = await db
            .SyncCursors.AsNoTracking()
            .Where(row => row.UserId == UserId)
            .Select(row => new { row.Name, row.Value })
            .ToArrayAsync(ct);
        DateTimeOffset? pulled = cursors
            .Where(row => row.Name == SyncCursors.LastPull)
            .Select(row => DateTimeOffset.TryParse(row.Value, out var at) ? at : (DateTimeOffset?)null)
            .Max();
        int Over(string name) =>
            cursors
                .Where(row => row.Name == name)
                .Sum(row => int.TryParse(row.Value, CultureInfo.InvariantCulture, out var count) ? count : 0);
        return new(
            providers.Any(provider => provider.Account != null),
            all.Max(row => row.Last),
            Of(SyncStates.Synced),
            Of(SyncStates.PendingPush),
            Of(SyncStates.PendingPull),
            Of(SyncStates.Conflict),
            Of(SyncStates.LocalOnly),
            options.Enabled,
            waiting.Length,
            truncated,
            waiting.Length > 0 ? waiting[0].NextAttemptUtc : null,
            waiting.Length > 0 ? waiting[0].LastError : null,
            pulled,
            Over(SyncCursors.OverLimitTasks),
            Over(SyncCursors.OverLimitEvents)
        );
    }
}
