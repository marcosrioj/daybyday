using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncDue;

internal sealed class GetSyncDueQueryHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    IEnumerable<IPlanningProvider> providers,
    SyncOptions options
) : IRequestHandler<GetSyncDueQuery, bool>
{
    private Guid UserId => user.UserId;

    // True when a connected provider should be read now: never read, the poll interval passed, a notification arrived
    // after the last read, or a push is due again.
    public async Task<bool> Handle(GetSyncDueQuery query, CancellationToken ct)
    {
        var connected = providers.Where(provider => provider.Account != null).ToArray();
        if (connected.Length == 0)
        {
            return false;
        }
        var ids = connected.Select(provider => provider.Id).ToArray();
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var cursors = await db
            .SyncCursors.AsNoTracking()
            .Where(row => row.UserId == UserId)
            .ToDictionaryAsync(row => (row.Provider, row.Name), row => row.Value, ct);
        DateTimeOffset? At(string provider, string name) =>
            cursors.TryGetValue((provider, name), out var value) && DateTimeOffset.TryParse(value, out var at)
                ? at
                : null;
        if (
            connected.Any(provider =>
                At(provider.Id, SyncCursors.LastPull) is not { } pulled
                || now - pulled >= options.PollInterval
                || now < pulled
                || At(provider.Id, SyncCursors.PullRequested) > pulled
            )
        )
        {
            return true;
        }
        return await db.SyncQueue.AnyAsync(
                row =>
                    row.UserId == UserId
                    && ids.Contains(row.Provider)
                    && row.State == SyncQueueEntry.Queued
                    && row.NextAttemptUtc <= now,
                ct
            )
            || await ReadyTasks(db)
                .AnyAsync(
                    row =>
                        row.SyncState == SyncStates.PendingPush
                        && row.ExternalEtag != null
                        && ids.Contains(row.Provider!),
                    ct
                )
            || await db.Events.AnyAsync(
                row =>
                    row.UserId == UserId
                    && row.SyncState == SyncStates.PendingPush
                    && row.ExternalEtag != null
                    && ids.Contains(row.Provider!)
                    && !db.SyncQueue.Any(q => q.RecordId == row.Id),
                ct
            )
            || await NewRecordsWait(db, ids, ct);
    }

    // The tasks that can be sent: a provider holds their list and the task they are under. Neither a task that waits for
    // these nor one that is retrying or in conflict is counted, so it never keeps every tick busy.
    private IQueryable<TaskEntry> ReadyTasks(PlanningDbContext db) =>
        db.Tasks.Where(row =>
            row.UserId == UserId
            && (
                row.DeletedUtc != null
                || db.TaskLists.Any(list => list.Id == row.ListId && list.ExternalId != null)
                    && !db.Tasks.Any(above =>
                        above.Id == row.ParentId && above.DeletedUtc == null && above.ExternalEtag == null
                    )
            )
            && !db.SyncQueue.Any(q => q.RecordId == row.Id)
        );

    // A record without a link waits to be created, once what it needs exists at the provider, such as the series of an
    // exception.
    private async Task<bool> NewRecordsWait(PlanningDbContext db, string[] ids, CancellationToken ct) =>
        await db.TaskLists.AnyAsync(
            row =>
                row.UserId == UserId
                && row.ExternalId == null
                && row.DeletedUtc == null
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
                && !db.SyncQueue.Any(q => q.RecordId == row.Id),
            ct
        )
        || await db.TaskLists.AnyAsync(
            row =>
                row.UserId == UserId
                && row.ExternalId != null
                && ids.Contains(row.Provider!)
                && row.DeletedUtc != null
                && row.SyncState == SyncStates.PendingPush
                && !db.SyncQueue.Any(q => q.RecordId == row.Id),
            ct
        )
        || await ReadyTasks(db)
            .AnyAsync(
                row =>
                    row.ExternalEtag == null
                    && row.DeletedUtc == null
                    && !row.ReadOnly
                    && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush),
                ct
            )
        || await db.Events.AnyAsync(
            row =>
                row.UserId == UserId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
                && (
                    row.SeriesId == null
                    || db.Events.Any(series => series.Id == row.SeriesId && series.ExternalEtag != null)
                )
                && !db.SyncQueue.Any(q => q.RecordId == row.Id),
            ct
        );
}
