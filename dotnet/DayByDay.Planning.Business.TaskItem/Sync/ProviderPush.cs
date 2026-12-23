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
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.ExternalEtag = etag;
            row.PushTruncated = truncated;
            row.LastSyncedUtc = now;
        }
        else
        {
            var row = await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.ExternalEtag = etag;
            row.PushTruncated = truncated;
            row.LastSyncedUtc = now;
        }
        await Finish(db, kind, id, truncated, ct);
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
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.LastSyncedUtc = now;
        }
        else
        {
            var row = await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            row.Provider = provider.Id;
            row.ExternalId = externalId;
            row.ExternalEtag = etag;
            row.PushTruncated = truncated;
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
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
    // which the user settles. Anything else waits with backoff and is never dropped.
    public async Task Failed(
        string kind,
        Guid id,
        ApiErrorException error,
        Func<Task<string?>> readRemote,
        CancellationToken ct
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
