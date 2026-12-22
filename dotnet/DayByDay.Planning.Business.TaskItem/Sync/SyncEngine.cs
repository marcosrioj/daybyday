using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// Keeps one user's tasks and events in step with the providers they connected. The local database stays the source of
// truth. This class decides when to run and settles conflicts. ProviderSync does the work of one provider.
internal sealed class SyncEngine(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    IEnumerable<IPlanningProvider> providers,
    ImportStore import,
    SyncOptions options
)
{
    private Guid UserId => user.UserId;

    private IPlanningProvider[] Connected() =>
        providers.Where(provider => provider.Account != null).ToArray();

    public async Task<SyncRunDto> Run(CancellationToken ct)
    {
        var tally = new SyncTally();
        var connected = false;
        // New local records go to the first provider that could be read. The others only sync what is linked to them.
        foreach (var provider in Connected())
        {
            connected |= await new ProviderSync(factory, UserId, clock, provider, import, options).Run(
                !connected,
                tally,
                ct
            );
        }
        if (!connected)
        {
            tally.Notes.Add(ImportStore.NotConnected);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var conflicts = connected
            ? await db.SyncQueue.CountAsync(
                row => row.UserId == UserId && row.State == SyncQueueEntry.Conflict,
                ct
            )
            : 0;
        return new(
            connected,
            tally.Created,
            tally.Updated,
            tally.Unchanged,
            tally.Skipped,
            tally.Pushed,
            tally.Retrying,
            conflicts,
            tally.Truncated,
            tally.Notes.Distinct().ToArray()
        );
    }

    internal static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    // A notification from a provider asks for an early pull. It carries no data and changes nothing by itself. The
    // channel, found by its ID and proved by its secret token, names the user and the provider.
    public async Task<bool> Notify(Guid channelId, string token, string state, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var channel = await db
            .SyncChannels.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == channelId, ct);
        if (
            channel == null
            || channel.ExpiresUtc <= clock.GetUtcNow()
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(channel.TokenHash),
                Encoding.ASCII.GetBytes(Hash(token))
            )
        )
        {
            return false;
        }
        if (state != "sync")
        {
            var now = clock.GetUtcNow();
            await SyncCursors.Set(
                factory,
                channel.UserId,
                channel.Provider,
                SyncCursors.PullRequested,
                now.ToString("O"),
                now,
                ct
            );
        }
        return true;
    }

    // True when a connected provider should be read now: never read, the poll interval passed, a notification arrived
    // after the last read, or a push is due again.
    public async Task<bool> Due(CancellationToken ct)
    {
        var connected = Connected();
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
            || await db.Tasks.AnyAsync(
                row =>
                    row.UserId == UserId
                    && row.SyncState == SyncStates.PendingPush
                    && row.ExternalEtag != null
                    && ids.Contains(row.Provider!)
                    && !db.SyncQueue.Any(q => q.RecordId == row.Id),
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

    // A record without a link waits to be created, once what it needs exists at the provider: a task needs its list and
    // its parent, an exception its series. One that is retrying or in conflict is not counted, so it never keeps
    // every tick busy.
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
        || await db.Tasks.AnyAsync(
            row =>
                row.UserId == UserId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
                && db.TaskLists.Any(list => list.Id == row.ListId && list.ExternalId != null)
                && (
                    row.ParentId == null
                    || db.Tasks.Any(parent => parent.Id == row.ParentId && parent.ExternalEtag != null)
                )
                && !db.SyncQueue.Any(q => q.RecordId == row.Id),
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

    // ---- conflicts ----

    public async Task<SyncConflictDto[]> Conflicts(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entries = await db
            .SyncQueue.AsNoTracking()
            .Where(row => row.UserId == UserId && row.State == SyncQueueEntry.Conflict)
            .OrderBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        var result = new List<SyncConflictDto>();
        foreach (var entry in entries)
        {
            string? title = null;
            string? local = null;
            if (entry.Kind == SyncQueues.Task)
            {
                var row = await db
                    .Tasks.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == entry.RecordId, ct);
                title = row?.Title;
                local = row == null ? null : TaskStore.Snapshot(row, []);
            }
            else if (entry.Kind == SyncQueues.Event)
            {
                var row = await db
                    .Events.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == entry.RecordId, ct);
                title = row?.Title;
                local = row == null ? null : EventStore.Snapshot(row);
            }
            else if (entry.Kind == SyncQueues.List)
            {
                var row = await db
                    .TaskLists.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == entry.RecordId, ct);
                title = row?.Title;
                local =
                    row == null
                        ? null
                        : JsonSerializer.Serialize(
                            new { title = row.Title, deleted = row.DeletedUtc != null },
                            PlanningJson.Options
                        );
            }
            if (title == null)
            {
                continue;
            }
            result.Add(
                new(
                    entry.Kind,
                    entry.RecordId.ToString("D"),
                    title,
                    entry.LastError ?? SyncQueues.BothSides,
                    entry.Provider,
                    entry.UpdatedUtc,
                    Element(local),
                    Element(entry.RemoteJson)
                )
            );
        }
        return result.ToArray();
    }

    private static JsonElement? Element(string? json) =>
        json == null ? null : JsonDocument.Parse(json).RootElement.Clone();

    // Keeps this app's version ("mine") or takes the provider's ("theirs"). Taking theirs first saves the local
    // one in the record history, so it can be undone.
    public async Task<bool> Resolve(string kind, string id, string keep, CancellationToken ct)
    {
        if (
            keep is not ("mine" or "theirs")
            || kind is not (SyncQueues.Task or SyncQueues.Event or SyncQueues.List)
        )
        {
            throw new ApiErrorException("invalid_sync_resolution");
        }
        if (!Guid.TryParse(id, out var record))
        {
            throw new ApiErrorException("invalid_sync_resolution");
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await SyncQueues.Find(db, UserId, kind, record, ct)
            ?? throw new ApiErrorException("sync_conflict_missing", 404);
        if (entry.State != SyncQueueEntry.Conflict)
        {
            throw new ApiErrorException("sync_conflict_missing", 404);
        }
        var now = clock.GetUtcNow();
        if (kind == SyncQueues.List)
        {
            await ResolveList(db, entry, record, keep, now, ct);
            return true;
        }
        var remoteGone = entry.RemoteJson == null;
        var etag =
            entry.RemoteJson == null ? null
            : JsonDocument.Parse(entry.RemoteJson).RootElement.TryGetProperty("etag", out var tag)
                ? tag.GetString()
            : null;
        if (kind == SyncQueues.Task)
        {
            var row = await db.Tasks.FirstOrDefaultAsync(
                item => item.UserId == UserId && item.Id == record,
                ct
            ) ?? throw new ApiErrorException("sync_conflict_missing", 404);
            var items = await db
                .TaskItems.AsNoTracking()
                .Where(item => item.TaskId == record)
                .ToArrayAsync(ct);
            var before = TaskStore.Snapshot(row, items);
            Choose(keep, remoteGone, etag, (state, newTag, link, deleted) =>
            {
                row.SyncState = state;
                // Without its copy the record has no link. One that never had a copy keeps where it came from.
                if (!link && row.ExternalEtag != null)
                {
                    row.ExternalId = null;
                    row.Provider = null;
                }
                row.ExternalEtag = link ? newTag ?? row.ExternalEtag : null;
                if (deleted)
                {
                    row.DeletedUtc = now;
                }
            });
            if (keep == "theirs" && remoteGone)
            {
                row.Version++;
                row.UpdatedUtc = now;
                PlanningHistory.Add(
                    db,
                    UserId,
                    PlanningHistory.Task,
                    row.Id,
                    row.Version,
                    "sync",
                    Guid.NewGuid(),
                    "system",
                    before,
                    TaskStore.Snapshot(row, items),
                    now
                );
            }
        }
        else
        {
            var row = await db.Events.FirstOrDefaultAsync(
                item => item.UserId == UserId && item.Id == record,
                ct
            ) ?? throw new ApiErrorException("sync_conflict_missing", 404);
            var before = EventStore.Snapshot(row);
            Choose(keep, remoteGone, etag, (state, newTag, link, deleted) =>
            {
                row.SyncState = state;
                // Without its copy the record has no link. One that never had a copy keeps where it came from.
                if (!link && row.ExternalEtag != null)
                {
                    row.ExternalId = null;
                    row.Provider = null;
                }
                row.ExternalEtag = link ? newTag ?? row.ExternalEtag : null;
                if (deleted)
                {
                    row.DeletedUtc = now;
                }
            });
            if (keep == "theirs" && remoteGone)
            {
                row.Version++;
                row.UpdatedUtc = now;
                PlanningHistory.Add(
                    db,
                    UserId,
                    PlanningHistory.Event,
                    row.Id,
                    row.Version,
                    "sync",
                    Guid.NewGuid(),
                    "system",
                    before,
                    EventStore.Snapshot(row),
                    now
                );
            }
        }
        db.SyncQueue.Remove(entry);
        await db.SaveChangesAsync(ct);
        return true;
    }

    // A list that was deleted here while the provider still holds tasks in it. "theirs" brings the list back, so its
    // tasks stay with it and the next read refreshes it. "mine" deletes the list there as well, tasks included, on the
    // next run.
    private async Task ResolveList(
        PlanningDbContext db,
        SyncQueueEntry entry,
        Guid id,
        string keep,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var row = await db.TaskLists.FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct)
            ?? throw new ApiErrorException("sync_conflict_missing", 404);
        if (keep == "theirs")
        {
            row.DeletedUtc = null;
            row.Version++;
            row.UpdatedUtc = now;
            row.SyncState = SyncStates.PendingPull;
            db.SyncQueue.Remove(entry);
        }
        else
        {
            row.SyncState = SyncStates.PendingPush;
            entry.State = SyncQueueEntry.Queued;
            entry.Attempts = 0;
            entry.NextAttemptUtc = now;
            entry.LastError = ProviderSync.ForceDelete;
            entry.RemoteJson = null;
            entry.UpdatedUtc = now;
        }
        await db.SaveChangesAsync(ct);
    }

    // "theirs" asks for the provider's copy: the record waits to be pulled with an etag that no longer matches, so the
    // next read replaces it. When the provider deleted the record, "theirs" deletes it here and "mine" keeps it as a
    // local record.
    private static void Choose(
        string keep,
        bool remoteGone,
        string? etag,
        Action<string, string?, bool, bool> set
    )
    {
        if (keep == "theirs")
        {
            if (remoteGone)
            {
                set(SyncStates.Synced, null, true, true);
            }
            else
            {
                set(SyncStates.PendingPull, "", true, false);
            }
        }
        else if (remoteGone)
        {
            set(SyncStates.LocalOnly, null, false, false);
        }
        else
        {
            set(SyncStates.PendingPush, etag, true, false);
        }
    }
}
