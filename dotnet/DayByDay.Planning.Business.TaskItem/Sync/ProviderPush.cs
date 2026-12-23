using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// The bookkeeping that the push steps of a sync share: whether a record is due, how it is settled once the provider
// answered and what a failure leaves behind. One instance serves one step, and the step's handler decides what is sent.
internal sealed class ProviderPush(
    IDbContextFactory<PlanningDbContext> factory,
    Guid userId,
    IPlanningProvider provider,
    DateTimeOffset now
)
{
    private readonly List<string> notes = [];
    private int pushed;
    private int retrying;
    private int shortened;

    // Runs the step and counts what it did. What it did before the account was disconnected still counts.
    public async Task<SyncStepResult> Run(params Func<Task>[] parts)
    {
        var stopped = false;
        try
        {
            foreach (var part in parts)
            {
                await part();
            }
        }
        catch (ApiErrorException error) when (SyncRules.Disconnected(error))
        {
            stopped = true;
        }
        return new(pushed, retrying, shortened, notes.ToArray(), stopped);
    }

    public void Note(string note) => notes.Add(note);

    // A record that waits for a retry or for a choice of the user is not due.
    public async Task<(SyncQueueEntry? Entry, bool Due)> Gate(
        PlanningDbContext db,
        string kind,
        Guid id,
        CancellationToken ct
    )
    {
        var entry = await SyncQueues.Find(db, userId, kind, id, ct);
        return (
            entry,
            entry == null || (entry.State == SyncQueueEntry.Queued && entry.NextAttemptUtc <= now)
        );
    }

    // Settles an edit that the provider took. The edit that was pushed may not be the latest one. A newer edit keeps the
    // record waiting, with the etag the provider just assigned, so the next push passes the provider's precondition.
    // After a deletion there is no etag, because the record has no copy to push to. An undo then waits to be created.
    public async Task Settle(
        string kind,
        Guid id,
        int version,
        string? etag,
        bool truncated,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (kind == SyncQueues.List)
        {
            var row = await db.TaskLists.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.LastSyncedUtc = now;
        }
        else if (kind == SyncQueues.Task)
        {
            var row = await db.Tasks.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.SyncState = State(row.Version == version, etag, row.SyncState);
            row.ExternalEtag = etag;
            row.PushTruncated = truncated;
            row.LastSyncedUtc = now;
        }
        else
        {
            var row = await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.SyncState = State(row.Version == version, etag, row.SyncState);
            row.ExternalEtag = etag;
            row.PushTruncated = truncated;
            row.LastSyncedUtc = now;
            if (etag == null)
            {
                await UnlinkDates(db, id, ct);
            }
        }
        await Finish(db, kind, id, truncated, ct);
    }

    private static string State(bool latest, string? etag, string current) =>
        latest ? SyncStates.Synced : SyncStates.AfterLocalEdit(etag, current);

    // A deleted series takes the dates of it that had changed, so nothing of them waits any more. A date that an undo
    // brought back meanwhile waits to be created, like its series.
    private async Task UnlinkDates(PlanningDbContext db, Guid series, CancellationToken ct)
    {
        var dates = await db
            .Events.Where(row => row.UserId == userId && row.SeriesId == series)
            .ToArrayAsync(ct);
        foreach (var row in dates)
        {
            row.ExternalEtag = null;
            row.SyncState = row.DeletedUtc != null ? SyncStates.Synced : SyncStates.LocalOnly;
        }
        var ids = dates.Select(row => row.Id).ToArray();
        db.SyncQueue.RemoveRange(
            await db
                .SyncQueue.Where(entry => entry.UserId == userId && ids.Contains(entry.RecordId))
                .ToArrayAsync(ct)
        );
    }

    // Saves where a provider moved a task and its new etag at once, so a later failure in the run is no conflict.
    public async Task Moved(Guid id, Created moved, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db
            .Tasks.Where(row => row.UserId == userId && row.Id == id)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.ExternalId, moved.ExternalId)
                        .SetProperty(row => row.ExternalEtag, moved.Etag),
                ct
            );
    }

    // Links a record that was just created. An edit made while the call ran keeps the record waiting to be pushed, with
    // the etag the provider just assigned.
    public async Task Link(
        string kind,
        Guid id,
        int version,
        string externalId,
        string? etag,
        bool truncated,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (kind == SyncQueues.List)
        {
            var row = await db.TaskLists.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.Provider = provider.Id;
            row.ExternalId = externalId;
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.LastSyncedUtc = now;
        }
        else if (kind == SyncQueues.Task)
        {
            var row = await db.Tasks.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.Provider = provider.Id;
            row.ExternalId = externalId;
            row.ExternalEtag = etag;
            row.PushTruncated = truncated;
            row.SyncState = State(row.Version == version, etag, row.SyncState);
            row.LastSyncedUtc = now;
        }
        else
        {
            // A date that was dropped with an older rule of its series can still name this copy, and gives it up.
            await db
                .Events.Where(item =>
                    item.UserId == userId
                    && item.Provider == provider.Id
                    && item.ExternalId == externalId
                    && item.Id != id
                    && item.DeletedUtc != null
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(item => item.Provider, (string?)null)
                            .SetProperty(item => item.ExternalId, (string?)null)
                            .SetProperty(item => item.ExternalEtag, (string?)null),
                    ct
                );
            var row = await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.Provider = provider.Id;
            row.ExternalId = externalId;
            row.ExternalEtag = etag;
            row.PushTruncated = truncated;
            row.SyncState = State(row.Version == version, etag, row.SyncState);
            row.LastSyncedUtc = now;
        }
        await Finish(db, kind, id, truncated, ct);
    }

    private async Task Finish(
        PlanningDbContext db,
        string kind,
        Guid id,
        bool truncated,
        CancellationToken ct
    )
    {
        if (await SyncQueues.Find(db, userId, kind, id, ct) is { } entry)
        {
            db.SyncQueue.Remove(entry);
        }
        await db.SaveChangesAsync(ct);
        pushed++;
        shortened += truncated ? 1 : 0;
    }

    // The provider refused an edit. A refusal that will not change becomes a conflict with the provider's copy beside it,
    // which the user settles. Anything else waits with backoff and is never dropped. Deleted is the version of the record
    // that was being deleted: a copy that is gone already is what the deletion wanted.
    public async Task Failed(
        string kind,
        Guid id,
        ApiErrorException error,
        Func<Task<string?>> readRemote,
        CancellationToken ct,
        int? deleted = null
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!SyncRules.Settles(error))
        {
            Retry(db, kind, id, await SyncQueues.Find(db, userId, kind, id, ct), error.Message);
            await db.SaveChangesAsync(ct);
            return;
        }
        string? remote = null;
        try
        {
            remote = await readRemote();
            if (remote == null && deleted is { } version)
            {
                await Settle(kind, id, version, null, false, ct);
                return;
            }
        }
        catch (ApiErrorException)
        {
            // The provider could not be read just now. The conflict keeps no remote copy until it is read again.
        }
        await Conflict(db, kind, id, remote, error.Status == 409 ? SyncQueues.BothSides : error.Message, ct);
        await db.SaveChangesAsync(ct);
        Note("A record could not be pushed. Nothing was overwritten. Choose which version to keep.");
    }

    // The provider refused a new record. A refusal that will not change becomes a conflict with no remote copy.
    public async Task Refused(string kind, Guid id, ApiErrorException error, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (SyncRules.Settles(error))
        {
            await Conflict(db, kind, id, null, error.Message, ct);
            Note(
                $"A new record could not be created in {provider.Name}. Nothing was changed there. Choose what to do with it."
            );
        }
        else
        {
            Retry(db, kind, id, await SyncQueues.Find(db, userId, kind, id, ct), error.Message);
        }
        await db.SaveChangesAsync(ct);
    }

    // The record waits for the user to choose a version. The caller saves.
    public async Task Conflict(
        PlanningDbContext db,
        string kind,
        Guid id,
        string? remote,
        string reason,
        CancellationToken ct
    )
    {
        if (kind == SyncQueues.List)
        {
            var row = await db.TaskLists.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.SyncState = SyncStates.Conflict;
        }
        else if (kind == SyncQueues.Task)
        {
            var row = await db.Tasks.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.SyncState = SyncStates.Conflict;
        }
        else
        {
            var row = await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.SyncState = SyncStates.Conflict;
        }
        await SyncQueues.Conflict(db, userId, provider.Id, kind, id, remote, reason, now, ct);
    }

    // The record is tried again later. The caller saves.
    public void Retry(PlanningDbContext db, string kind, Guid id, SyncQueueEntry? entry, string code)
    {
        if (entry == null)
        {
            entry = new()
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Provider = provider.Id,
                Kind = kind,
                RecordId = id,
                State = SyncQueueEntry.Queued,
                CreatedUtc = now,
                UpdatedUtc = now,
            };
            db.SyncQueue.Add(entry);
        }
        entry.Attempts++;
        entry.LastError = code.Length > 64 ? code[..64] : code;
        entry.NextAttemptUtc = now + SyncRules.Backoff(entry.Attempts);
        entry.UpdatedUtc = now;
        retrying++;
    }
}
