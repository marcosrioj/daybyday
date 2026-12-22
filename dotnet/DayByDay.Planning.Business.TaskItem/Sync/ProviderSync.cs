using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// What the runs of one sync did, for every provider together.
internal sealed class SyncTally
{
    public int Created;
    public int Updated;
    public int Unchanged;
    public int Skipped;
    public int Pushed;
    public int Retrying;
    public int Truncated;
    public List<string> Notes { get; } = [];
}

// One run of one user against one connected provider. It reads the provider and applies what changed (the same import
// that matches records by their external ID), pushes the local edits the provider has not seen and keeps a watch
// channel alive. Only records linked to this provider are read and pushed. The user's first provider also receives
// the new local records, see ProviderSync.Create.cs. A record changed on both sides becomes a conflict and is never
// overwritten. A failed push waits with exponential backoff and is never dropped.
internal sealed partial class ProviderSync(
    IDbContextFactory<PlanningDbContext> factory,
    Guid userId,
    TimeProvider clock,
    IPlanningProvider provider,
    ImportStore import,
    SyncOptions options
)
{
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LastRetry = TimeSpan.FromHours(6);

    // 30 seconds, then doubling, never more than six hours.
    internal static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromTicks(
            Math.Min(LastRetry.Ticks, FirstRetry.Ticks * (1L << Math.Clamp(attempts - 1, 0, 20)))
        );

    private static readonly HashSet<string> Permanent =
    [
        "invalid_task",
        "task_read_only",
        "provider_denied",
        "event_read_only",
        "invalid_calendar_event",
        "task_missing",
        "calendar_event_missing",
    ];

    private static readonly HashSet<string> Disconnected = ["provider_disconnected", "provider_reconnect"];

    // Returns false when the provider turned out not to be connected.
    public async Task<bool> Run(bool creates, SyncTally tally, CancellationToken ct)
    {
        var data = await provider.Read(ct);
        if (data == null)
        {
            return false;
        }
        await MatchAccount(tally, ct);
        if (creates)
        {
            await Adopt(data, ct);
        }
        var pulled = await import.Apply(provider, data, false, ct, ImportMode.Sync);
        tally.Created += pulled.Created;
        tally.Updated += pulled.Updated;
        tally.Unchanged += pulled.Unchanged;
        tally.Skipped += pulled.Skipped;
        tally.Notes.AddRange(pulled.Notes);
        await SyncCursors.Set(
            factory,
            userId,
            provider.Id,
            SyncCursors.LastPull,
            clock.GetUtcNow().ToString("O"),
            clock.GetUtcNow(),
            ct
        );
        try
        {
            await PushLists(tally, ct);
            if (creates)
            {
                await CreateLists(tally, ct);
                await CreateTasks(tally, ct);
            }
            await PushTasks(tally, ct);
            if (creates)
            {
                await CreateEvents(tally, ct);
            }
            await PushEvents(tally, ct);
            await DeleteLists(tally, ct);
        }
        catch (ApiErrorException error) when (Disconnected.Contains(error.Message))
        {
            tally.Notes.Add($"{provider.Name} asked to sign in again, so the rest waits for the next run.");
        }
        await KeepChannel(tally, ct);
        return true;
    }

    // The links belong to one account. When the user connects another account of the same provider, its IDs mean
    // nothing there, so every record becomes a local one again. The run then links what matches and creates the rest.
    private async Task MatchAccount(SyncTally tally, CancellationToken ct)
    {
        var account = provider.Account ?? "";
        await using var db = await factory.CreateDbContextAsync(ct);
        var known = await db
            .SyncCursors.Where(row =>
                row.UserId == userId && row.Provider == provider.Id && row.Name == SyncCursors.Account
            )
            .Select(row => row.Value)
            .FirstOrDefaultAsync(ct);
        if (known == account)
        {
            return;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (known != null)
        {
            await SyncLinks.Remove(db, userId, provider.Id, ct);
            tally.Notes.Add(
                $"A different {provider.Name} account is connected, so your records are matched with it again."
            );
        }
        await SyncCursors.Put(db, userId, provider.Id, SyncCursors.Account, account, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // ---- push ----

    private async Task<(SyncQueueEntry? Entry, bool Due)> Gate(
        PlanningDbContext db,
        string kind,
        Guid id,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var entry = await SyncQueues.Find(db, userId, kind, id, ct);
        return (
            entry,
            entry == null || (entry.State == SyncQueueEntry.Queued && entry.NextAttemptUtc <= now)
        );
    }

    private async Task PushLists(SyncTally tally, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var rows = await db
            .TaskLists.Where(row =>
                row.UserId == userId
                && row.Provider == provider.Id
                && row.SyncState == SyncStates.PendingPush
                && row.ExternalId != null
            )
            .OrderBy(row => row.UpdatedUtc)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var row in rows)
        {
            var (entry, due) = await Gate(db, SyncQueues.List, row.Id, now, ct);
            if (!due)
            {
                continue;
            }
            if (row.DeletedUtc != null)
            {
                // A deleted list is deleted at the provider after its tasks were pushed. See DeleteLists.
                continue;
            }
            try
            {
                await provider.RenameList(row.ExternalId!, row.Title, ct);
                row.SyncState = SyncStates.Synced;
                row.LastSyncedUtc = now;
                if (entry != null)
                {
                    db.SyncQueue.Remove(entry);
                }
                tally.Pushed++;
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Retry(db, SyncQueues.List, row.Id, entry, error.Message, now, tally, ct);
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task PushTasks(SyncTally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == userId
                && row.Provider == provider.Id
                && row.SyncState == SyncStates.PendingPush
                && row.ExternalEtag != null
                && !row.ReadOnly
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
            if (row is not { SyncState: SyncStates.PendingPush })
            {
                continue;
            }
            var (entry, due) = await Gate(db, SyncQueues.Task, id, now, ct);
            if (!due)
            {
                continue;
            }
            var listExternal = await db
                .TaskLists.Where(item => item.Id == row.ListId && item.Provider == provider.Id)
                .Select(item => item.ExternalId)
                .FirstOrDefaultAsync(ct);
            if (listExternal == null)
            {
                continue;
            }
            var version = row.Version;
            var gone = row.DeletedUtc != null;
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            string? etag = row.ExternalEtag;
            try
            {
                if (gone)
                {
                    await provider.DeleteTask(row.ExternalId!, listExternal, row.ExternalEtag ?? "", ct);
                }
                else
                {
                    etag = await provider.PushTask(
                        new(
                            row.ExternalId!,
                            listExternal,
                            row.ExternalEtag ?? "",
                            row.Title,
                            text,
                            row.DueDate,
                            row.Deadline,
                            row.Completed
                        ),
                        ct
                    );
                }
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Failed(
                    db,
                    SyncQueues.Task,
                    row,
                    error,
                    entry,
                    now,
                    tally,
                    async () => Json(await provider.ReadTask(row.ExternalId!, listExternal, ct)),
                    ct
                );
                await db.SaveChangesAsync(ct);
                continue;
            }
            // The edit that was pushed may not be the latest one. A newer edit keeps the record waiting, with the
            // etag the provider just assigned, so the next push passes the provider's precondition.
            await Settled(factory, userId, SyncQueues.Task, id, version, etag, truncated, gone, now, ct);
            tally.Pushed++;
            tally.Truncated += truncated ? 1 : 0;
        }
    }

    private async Task PushEvents(SyncTally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == userId
                && row.Provider == provider.Id
                && row.SyncState == SyncStates.PendingPush
                && row.ExternalEtag != null
                && !row.ReadOnly
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db.Events.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
            if (row is not { SyncState: SyncStates.PendingPush })
            {
                continue;
            }
            var (entry, due) = await Gate(db, SyncQueues.Event, id, now, ct);
            if (!due)
            {
                continue;
            }
            var version = row.Version;
            var gone = row.DeletedUtc != null || row.Cancelled;
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            string? etag = row.ExternalEtag;
            try
            {
                if (gone)
                {
                    await provider.DeleteEvent(row.ExternalId!, row.ExternalEtag ?? "", ct);
                }
                else
                {
                    etag = await provider.PushEvent(
                        new(
                            row.ExternalId!,
                            Update(row, text, row.ExternalId!, row.ExternalEtag ?? ""),
                            Repeat(row)
                        ),
                        ct
                    );
                }
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Failed(
                    db,
                    SyncQueues.Event,
                    row,
                    error,
                    entry,
                    now,
                    tally,
                    async () => Json(await provider.ReadEvent(row.ExternalId!, ct)),
                    ct
                );
                await db.SaveChangesAsync(ct);
                continue;
            }
            await Settled(factory, userId, SyncQueues.Event, id, version, etag, truncated, gone, now, ct);
            tally.Pushed++;
            tally.Truncated += truncated ? 1 : 0;
        }
    }

    // The fields of an event or occurrence. A series master also sends its repeat rule, see Repeat.
    private static CalendarUpdateRequestDto Update(
        EventEntry row,
        string text,
        string externalId,
        string etag
    ) =>
        new(
            etag,
            externalId,
            row.Title,
            text,
            row.Zone ?? "UTC",
            row.StartDate,
            row.EndDate,
            row.StartUtc,
            row.EndUtc,
            "none",
            row.Location,
            row.Visibility,
            row.Transparency,
            row.ColorId,
            row.ReminderMode,
            PlanningJson.EventReminders(row.RemindersJson),
            PlanningJson.Attendees(row.AttendeesJson)
        );

    private static async Task Settled(
        IDbContextFactory<PlanningDbContext> factory,
        Guid userId,
        string kind,
        Guid id,
        int version,
        string? etag,
        bool truncated,
        bool gone,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (kind == SyncQueues.Task)
        {
            var row = await db.Tasks.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            Apply(row.Version == version, etag, gone, truncated, now, row.ExternalEtag, (state, tag, flag) =>
            {
                row.SyncState = state;
                row.ExternalEtag = tag;
                row.PushTruncated = flag;
                row.LastSyncedUtc = now;
            });
        }
        else
        {
            var row = await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            Apply(row.Version == version, etag, gone, truncated, now, row.ExternalEtag, (state, tag, flag) =>
            {
                row.SyncState = state;
                row.ExternalEtag = tag;
                row.PushTruncated = flag;
                row.LastSyncedUtc = now;
            });
        }
        var entry = await SyncQueues.Find(db, userId, kind, id, ct);
        if (entry != null)
        {
            db.SyncQueue.Remove(entry);
        }
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(
        bool unchanged,
        string? etag,
        bool gone,
        bool truncated,
        DateTimeOffset now,
        string? current,
        Action<string, string?, bool> set
    ) => set(unchanged ? SyncStates.Synced : SyncStates.PendingPush, gone ? current : etag, truncated);

    private async Task Failed(
        PlanningDbContext db,
        string kind,
        object row,
        ApiErrorException error,
        SyncQueueEntry? entry,
        DateTimeOffset now,
        SyncTally tally,
        Func<Task<string?>> readRemote,
        CancellationToken ct
    )
    {
        var id = row is TaskEntry task ? task.Id : ((EventEntry)row).Id;
        var code = error.Message;
        if (error.Status == 409 || Permanent.Contains(code))
        {
            string? remote = null;
            try
            {
                remote = await readRemote();
            }
            catch (ApiErrorException)
            {
                // The provider could not be read just now. The conflict keeps no remote copy until it is read again.
            }
            if (row is TaskEntry t)
            {
                t.SyncState = SyncStates.Conflict;
            }
            else
            {
                ((EventEntry)row).SyncState = SyncStates.Conflict;
            }
            await SyncQueues.Conflict(
                db,
                userId,
                provider.Id,
                kind,
                id,
                remote,
                error.Status == 409 ? SyncQueues.BothSides : code,
                now,
                ct
            );
            tally.Notes.Add(
                "A record could not be pushed. Nothing was overwritten. Choose which version to keep."
            );
            return;
        }
        await Retry(db, kind, id, entry, code, now, tally, ct);
    }

    private Task Retry(
        PlanningDbContext db,
        string kind,
        Guid id,
        SyncQueueEntry? entry,
        string code,
        DateTimeOffset now,
        SyncTally tally,
        CancellationToken ct
    )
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
        entry.NextAttemptUtc = now + Backoff(entry.Attempts);
        entry.UpdatedUtc = now;
        tally.Retrying++;
        return Task.CompletedTask;
    }

    private static string? Json<T>(T? record)
        where T : class => record == null ? null : PlanningJson.Write(record);

    // ---- watch channel ----

    private async Task KeepChannel(SyncTally tally, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.WebhookUrl))
        {
            return;
        }
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var live = await db
            .SyncChannels.Where(row => row.UserId == userId && row.Provider == provider.Id)
            .OrderByDescending(row => row.ExpiresUtc)
            .ToArrayAsync(ct);
        // Renew a day before it ends, so no change falls between two channels.
        if (live.Any(row => row.ExpiresUtc > now + TimeSpan.FromDays(1)))
        {
            return;
        }
        var id = Guid.NewGuid();
        var token = Convert
            .ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_');
        try
        {
            var channel = await provider.Watch(id, options.WebhookUrl, token, ct);
            db.SyncChannels.Add(
                new()
                {
                    Id = id,
                    UserId = userId,
                    Provider = provider.Id,
                    ResourceId = channel.ResourceId,
                    TokenHash = SyncEngine.Hash(token),
                    ExpiresUtc = channel.Expires,
                    CreatedUtc = now,
                }
            );
            foreach (var old in live)
            {
                try
                {
                    await provider.StopChannel(old.Id, old.ResourceId, ct);
                }
                catch (ApiErrorException)
                {
                    // An old channel that cannot be stopped expires by itself.
                }
                db.SyncChannels.Remove(old);
            }
            await db.SaveChangesAsync(ct);
        }
        catch (ApiErrorException error)
        {
            tally.Notes.Add(
                $"The calendar watch could not start ({error.Message}), so the sync keeps polling."
            );
        }
    }
}
