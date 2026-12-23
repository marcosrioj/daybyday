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

    // What the choice makes of a task or event. A record that is not linked has no copy at the provider.
    private sealed record Choice(string State, string? Etag, bool Linked, bool Deleted);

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
    // read replaces it. When the provider deleted the record, "theirs" deletes it here and "mine" keeps it as a local
    // record.
    private static Choice Choose(string keep, string? remoteJson)
    {
        if (remoteJson == null)
        {
            return keep == "theirs"
                ? new(SyncStates.Synced, null, true, true)
                : new(SyncStates.LocalOnly, null, false, false);
        }
        if (keep == "theirs")
        {
            return new(SyncStates.PendingPull, "", true, false);
        }
        using var remote = JsonDocument.Parse(remoteJson);
        var etag = remote.RootElement.TryGetProperty("etag", out var tag) ? tag.GetString() : null;
        return new(SyncStates.PendingPush, etag, true, false);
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
        // Without its copy the record has no link. One that never had a copy keeps where it came from.
        if (!choice.Linked && row.ExternalEtag != null)
        {
            row.ExternalId = null;
            row.Provider = null;
        }
        row.ExternalEtag = choice.Linked ? choice.Etag ?? row.ExternalEtag : null;
        if (choice.Deleted)
        {
            row.DeletedUtc = now;
            row.Version++;
            row.UpdatedUtc = now;
            Record(db, PlanningHistory.Task, id, row.Version, before, TaskStore.Snapshot(row, items), now);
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
        // Without its copy the record has no link. One that never had a copy keeps where it came from.
        if (!choice.Linked && row.ExternalEtag != null)
        {
            row.ExternalId = null;
            row.Provider = null;
        }
        row.ExternalEtag = choice.Linked ? choice.Etag ?? row.ExternalEtag : null;
        if (choice.Deleted)
        {
            row.DeletedUtc = now;
            row.Version++;
            row.UpdatedUtc = now;
            Record(db, PlanningHistory.Event, id, row.Version, before, EventStore.Snapshot(row), now);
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
