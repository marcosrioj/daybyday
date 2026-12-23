using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.ResolveSyncConflict;

// Keeps this app's version ("mine") or takes the provider's ("theirs"). Taking theirs first saves the local one in the
// record history, so it can be undone.
internal sealed class ResolveSyncConflictCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<ResolveSyncConflictCommand, bool>
{
    private Guid UserId => user.UserId;

    // What the choice makes of a task or event. Without an etag it has no copy at the provider.
    private sealed record Choice(string State, string? Etag, bool Theirs);

    public async Task<bool> Handle(ResolveSyncConflictCommand command, CancellationToken ct)
    {
        var (kind, id, keep) = command;
        if (
            keep is not ("mine" or "theirs")
            || kind is not (SyncQueues.Task or SyncQueues.Event or SyncQueues.List)
            || !Guid.TryParse(id, out var record)
        )
        {
            throw new ApiErrorException("invalid_sync_resolution");
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await SyncQueues.Find(db, UserId, kind, record, ct);
        if (entry?.State != SyncQueueEntry.Conflict)
        {
            throw Missing();
        }
        var now = clock.GetUtcNow();
        if (kind == SyncQueues.List)
        {
            await ResolveList(db, entry, keep, now, ct);
        }
        else
        {
            var choice = Choose(keep, entry.RemoteJson);
            await (
                kind == SyncQueues.Task
                    ? ResolveTask(db, record, choice, now, ct)
                    : ResolveEvent(db, record, choice, now, ct)
            );
            db.SyncQueue.Remove(entry);
        }
        await db.SaveChangesAsync(ct);
        return true;
    }

    // "theirs" asks for the provider's copy: the record waits to be pulled with an etag that no longer matches, so the next
    // read replaces it. When the provider deleted the record, "theirs" deletes it here and "mine" waits to be created
    // there again.
    private static Choice Choose(string keep, string? remoteJson)
    {
        var theirs = keep == "theirs";
        if (remoteJson == null)
        {
            return new(theirs ? SyncStates.Synced : SyncStates.LocalOnly, null, theirs);
        }
        using var remote = JsonDocument.Parse(remoteJson);
        return theirs
            ? new(SyncStates.PendingPull, "", true)
            : new(SyncStates.PendingPush, remote.RootElement.GetProperty("etag").GetString(), false);
    }

    private async Task ResolveTask(
        PlanningDbContext db,
        Guid id,
        Choice choice,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var row = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct)
            ?? throw Missing();
        var items = await db
            .TaskItems.AsNoTracking()
            .Where(item => item.UserId == UserId && item.TaskId == id)
            .ToArrayAsync(ct);
        var before = TaskStore.Snapshot(row, items);
        row.SyncState = choice.State;
        row.ExternalEtag = choice.Etag;
        if (choice is { Theirs: true, Etag: null })
        {
            row.DeletedUtc = now;
            row.Version++;
            row.UpdatedUtc = now;
            Record(db, PlanningHistory.Task, id, row.Version, before, TaskStore.Snapshot(row, items), now);
        }
        else if (choice.Theirs)
        {
            row.DeletedUtc = null;
        }
    }

    private async Task ResolveEvent(
        PlanningDbContext db,
        Guid id,
        Choice choice,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var row = await db.Events.FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct)
            ?? throw Missing();
        var before = EventStore.Snapshot(row);
        row.SyncState = choice.State;
        row.ExternalEtag = choice.Etag;
        if (choice is { Theirs: true, Etag: null })
        {
            // A deleted date stays as a cancelled one, so its series does not show it again.
            row.Cancelled = row.SeriesId != null;
            row.DeletedUtc = row.SeriesId == null ? now : null;
            row.Version++;
            row.UpdatedUtc = now;
            Record(db, PlanningHistory.Event, id, row.Version, before, EventStore.Snapshot(row), now);
        }
        else if (choice.Theirs && row.DeletedUtc is { } deleted)
        {
            // The dates that were deleted with a series come back with it.
            row.DeletedUtc = null;
            await db
                .Events.Where(item =>
                    item.UserId == UserId
                    && item.SeriesId == id
                    && item.DeletedUtc == deleted
                    && item.ExternalEtag != null
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(item => item.DeletedUtc, (DateTimeOffset?)null)
                            .SetProperty(item => item.ExternalEtag, "")
                            .SetProperty(item => item.SyncState, SyncStates.PendingPull),
                    ct
                );
        }
    }

    // A list that was deleted here while the provider still holds tasks in it. "theirs" brings the list back, so its tasks
    // stay with it and the next read refreshes it. "mine" deletes the list there as well, tasks included, on the next run.
    private async Task ResolveList(
        PlanningDbContext db,
        SyncQueueEntry entry,
        string keep,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var row = await db.TaskLists.FirstOrDefaultAsync(
            item => item.UserId == UserId && item.Id == entry.RecordId,
            ct
        ) ?? throw Missing();
        if (keep == "theirs")
        {
            row.DeletedUtc = null;
            row.Version++;
            row.UpdatedUtc = now;
            row.SyncState = SyncStates.PendingPull;
            db.SyncQueue.Remove(entry);
            return;
        }
        row.SyncState = SyncStates.PendingPush;
        entry.State = SyncQueueEntry.Queued;
        entry.Attempts = 0;
        entry.NextAttemptUtc = now;
        entry.LastError = SyncRules.ForceDelete;
        entry.RemoteJson = null;
        entry.UpdatedUtc = now;
    }

    private void Record(
        PlanningDbContext db,
        string kind,
        Guid id,
        int version,
        string before,
        string after,
        DateTimeOffset now
    ) =>
        PlanningHistory.Add(
            db,
            UserId,
            kind,
            id,
            version,
            "sync",
            Guid.NewGuid(),
            "system",
            before,
            after,
            now
        );

    private static ApiErrorException Missing() => new("sync_conflict_missing", 404);
}
