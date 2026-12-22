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

// One run reads Google and applies what changed (the same import that matches records by Google ID), pushes the local
// edits and the new local records that Google has not seen, and keeps a watch channel alive. A record changed on both sides becomes a conflict
// and is never overwritten. A failed push waits with exponential backoff and is never dropped.
internal sealed partial class SyncEngine(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    Lazy<IGoogleSync> reach,
    ImportStore import,
    SyncOptions options
)
{
    internal const string LastPull = "last_pull";
    internal const string PullRequested = "pull_requested";
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LastRetry = TimeSpan.FromHours(6);

    // Google is reached only by a run. Listing and settling conflicts and taking a notification never need it.
    private IGoogleSync google => reach.Value;

    private Guid UserId => user.UserId;

    // 30 seconds, then doubling, never more than six hours.
    internal static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromTicks(
            Math.Min(LastRetry.Ticks, FirstRetry.Ticks * (1L << Math.Clamp(attempts - 1, 0, 20)))
        );

    private static readonly HashSet<string> Permanent =
    [
        "invalid_google_task",
        "google_task_read_only",
        "google_tasks_denied",
        "google_calendar_forbidden",
        "invalid_calendar_event",
        "google_task_missing",
        "calendar_event_missing",
    ];

    private static readonly HashSet<string> Disconnected = ["google_tasks_disconnected", "google_reconnect"];

    private sealed class Tally
    {
        public int Pushed;
        public int Retrying;
        public int Truncated;
        public List<string> Notes { get; } = [];
    }

    public async Task<SyncRunDto> Run(CancellationToken ct)
    {
        var data = await google.Read(ct);
        if (data == null)
        {
            return new(
                false,
                false,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                ["Google is not connected, so nothing was read."]
            );
        }
        await Adopt(data, ct);
        var pulled = await import.Apply(data, false, ct, ImportMode.Sync);
        var now = clock.GetUtcNow();
        await SetCursor(LastPull, now.ToString("O"), ct);
        var tally = new Tally();
        foreach (var note in pulled.Notes)
        {
            tally.Notes.Add(note);
        }
        try
        {
            await PushLists(tally, ct);
            await CreateLists(tally, ct);
            await CreateTasks(tally, ct);
            await PushTasks(tally, ct);
            await CreateEvents(tally, ct);
            await PushEvents(tally, ct);
            await DeleteLists(tally, ct);
        }
        catch (ApiErrorException error) when (Disconnected.Contains(error.Message))
        {
            tally.Notes.Add("Google asked to sign in again, so the rest waits for the next run.");
        }
        await KeepChannel(tally, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        var conflicts = await db.SyncQueue.CountAsync(
            row => row.UserId == UserId && row.State == SyncQueueEntry.Conflict,
            ct
        );
        return new(
            true,
            false,
            pulled.Created,
            pulled.Updated,
            pulled.Unchanged,
            pulled.Skipped,
            tally.Pushed,
            tally.Retrying,
            conflicts,
            tally.Truncated,
            tally.Notes.Distinct().ToArray()
        );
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
        var entry = await SyncQueues.Find(db, UserId, kind, id, ct);
        return (
            entry,
            entry == null || (entry.State == SyncQueueEntry.Queued && entry.NextAttemptUtc <= now)
        );
    }

    private async Task PushLists(Tally tally, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var rows = await db
            .TaskLists.Where(row =>
                row.UserId == UserId && row.SyncState == SyncStates.PendingPush && row.GoogleId != null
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
                // A deleted list is deleted at Google after its tasks were pushed. See DeleteLists.
                continue;
            }
            try
            {
                await google.RenameList(row.GoogleId!, row.Title, ct);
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

    private async Task PushTasks(Tally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.SyncState == SyncStates.PendingPush
                && row.GoogleId != null
                && !row.ReadOnly
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db.Tasks.FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { SyncState: SyncStates.PendingPush })
            {
                continue;
            }
            var (entry, due) = await Gate(db, SyncQueues.Task, id, now, ct);
            if (!due)
            {
                continue;
            }
            var listGoogle = await db
                .TaskLists.Where(item => item.Id == row.ListId)
                .Select(item => item.GoogleId)
                .FirstOrDefaultAsync(ct);
            if (listGoogle == null)
            {
                continue;
            }
            var version = row.Version;
            var gone = row.DeletedUtc != null;
            var text = SyncQueues.Shorten(row.Description, out var truncated);
            string? etag = row.GoogleEtag;
            try
            {
                if (gone)
                {
                    await google.DeleteTask(row.GoogleId!, listGoogle, row.GoogleEtag ?? "", ct);
                }
                else
                {
                    etag = await google.PushTask(
                        new(
                            row.GoogleId!,
                            listGoogle,
                            row.GoogleEtag ?? "",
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
                    () => google.ReadTask(row.GoogleId!, listGoogle, ct),
                    ct
                );
                await db.SaveChangesAsync(ct);
                continue;
            }
            // The edit that was pushed may not be the latest one. A newer edit keeps the record waiting, with the
            // etag Google just assigned, so the next push passes Google's precondition.
            await Settled(factory, UserId, SyncQueues.Task, id, version, etag, truncated, gone, now, ct);
            tally.Pushed++;
            tally.Truncated += truncated ? 1 : 0;
        }
    }

    private async Task PushEvents(Tally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.SyncState == SyncStates.PendingPush
                && row.GoogleId != null
                && !row.ReadOnly
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db.Events.FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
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
            var text = SyncQueues.Shorten(row.Description, out var truncated);
            string? etag = row.GoogleEtag;
            try
            {
                if (gone)
                {
                    await google.DeleteEvent(row.GoogleId!, row.GoogleEtag ?? "", ct);
                }
                else
                {
                    etag = await google.PushEvent(
                        new(
                            row.GoogleId!,
                            Update(row, text, row.GoogleId!, row.GoogleEtag ?? ""),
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
                    () => google.ReadEvent(row.GoogleId!, ct),
                    ct
                );
                await db.SaveChangesAsync(ct);
                continue;
            }
            await Settled(factory, UserId, SyncQueues.Event, id, version, etag, truncated, gone, now, ct);
            tally.Pushed++;
            tally.Truncated += truncated ? 1 : 0;
        }
    }

    // The fields of an event or occurrence. A series master also sends its repeat rule, see Repeat.
    private static Models.Planning.Dtos.Calendar.CalendarUpdateRequestDto Update(
        EventEntry row,
        string text,
        string googleId,
        string etag
    ) =>
        new(
            etag,
            googleId,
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
            Apply(row.Version == version, etag, gone, truncated, now, row.GoogleEtag, (state, tag, flag) =>
            {
                row.SyncState = state;
                row.GoogleEtag = tag;
                row.PushTruncated = flag;
                row.LastSyncedUtc = now;
            });
        }
        else
        {
            var row = await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            Apply(row.Version == version, etag, gone, truncated, now, row.GoogleEtag, (state, tag, flag) =>
            {
                row.SyncState = state;
                row.GoogleEtag = tag;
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
        Tally tally,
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
                // Google could not be read just now. The conflict keeps no remote copy until it is read again.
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
                UserId,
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
        Tally tally,
        CancellationToken ct
    )
    {
        if (entry == null)
        {
            entry = new()
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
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

    // ---- watch channel and cursors ----

    private async Task KeepChannel(Tally tally, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.WebhookUrl))
        {
            return;
        }
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var live = await db
            .SyncChannels.Where(row => row.UserId == UserId)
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
            var channel = await google.Watch(id, options.WebhookUrl, token, ct);
            db.SyncChannels.Add(
                new()
                {
                    Id = id,
                    UserId = UserId,
                    ResourceId = channel.ResourceId,
                    TokenHash = Hash(token),
                    ExpiresUtc = channel.Expires,
                    CreatedUtc = now,
                }
            );
            foreach (var old in live)
            {
                try
                {
                    await google.StopChannel(old.Id, old.ResourceId, ct);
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

    internal static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    // A notification from Google asks for an early pull. It carries no data and changes nothing by itself.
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
            await SetCursor(PullRequested, clock.GetUtcNow().ToString("O"), ct, channel.UserId);
        }
        return true;
    }

    private async Task SetCursor(string name, string value, CancellationToken ct, Guid? owner = null)
    {
        var id = owner ?? UserId;
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.SyncCursors.FirstOrDefaultAsync(
            item => item.UserId == id && item.Name == name,
            ct
        );
        var now = clock.GetUtcNow();
        if (row == null)
        {
            db.SyncCursors.Add(
                new()
                {
                    UserId = id,
                    Name = name,
                    Value = value,
                    UpdatedUtc = now,
                }
            );
        }
        else
        {
            row.Value = value;
            row.UpdatedUtc = now;
        }
        await db.SaveChangesAsync(ct);
    }

    // True when Google should be read now: never read, the poll interval passed, a notification arrived after the
    // last read, or a push is due again.
    public async Task<bool> Due(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var cursors = await db
            .SyncCursors.AsNoTracking()
            .Where(row => row.UserId == UserId && (row.Name == LastPull || row.Name == PullRequested))
            .ToDictionaryAsync(row => row.Name, row => row.Value, ct);
        if (!cursors.TryGetValue(LastPull, out var last) || !DateTimeOffset.TryParse(last, out var pulled))
        {
            return true;
        }
        if (now - pulled >= options.PollInterval || now < pulled)
        {
            return true;
        }
        if (
            cursors.TryGetValue(PullRequested, out var asked)
            && DateTimeOffset.TryParse(asked, out var when)
            && when > pulled
        )
        {
            return true;
        }
        return await db.SyncQueue.AnyAsync(
                row =>
                    row.UserId == UserId && row.State == SyncQueueEntry.Queued && row.NextAttemptUtc <= now,
                ct
            )
            || await db.Tasks.AnyAsync(
                row =>
                    row.UserId == UserId
                    && row.SyncState == SyncStates.PendingPush
                    && row.GoogleId != null
                    && !db.SyncQueue.Any(q => q.RecordId == row.Id),
                ct
            )
            || await db.Events.AnyAsync(
                row =>
                    row.UserId == UserId
                    && row.SyncState == SyncStates.PendingPush
                    && row.GoogleId != null
                    && !db.SyncQueue.Any(q => q.RecordId == row.Id),
                ct
            )
            || await NewRecordsWait(db, ct);
    }

    // A record with no Google link waits to be created, once what it needs exists at Google: a task needs its list and
    // its parent, an exception its series. One that is retrying or in conflict is not counted, so it never keeps
    // every tick busy.
    private async Task<bool> NewRecordsWait(PlanningDbContext db, CancellationToken ct) =>
        await db.TaskLists.AnyAsync(
            row =>
                row.UserId == UserId
                && row.GoogleId == null
                && row.DeletedUtc == null
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
                && !db.SyncQueue.Any(q => q.RecordId == row.Id),
            ct
        )
        || await db.TaskLists.AnyAsync(
            row =>
                row.UserId == UserId
                && row.GoogleId != null
                && row.DeletedUtc != null
                && row.SyncState == SyncStates.PendingPush
                && !db.SyncQueue.Any(q => q.RecordId == row.Id),
            ct
        )
        || await db.Tasks.AnyAsync(
            row =>
                row.UserId == UserId
                && row.GoogleId == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
                && db.TaskLists.Any(list => list.Id == row.ListId && list.GoogleId != null)
                && (
                    row.ParentId == null
                    || db.Tasks.Any(parent => parent.Id == row.ParentId && parent.GoogleId != null)
                )
                && !db.SyncQueue.Any(q => q.RecordId == row.Id),
            ct
        )
        || await db.Events.AnyAsync(
            row =>
                row.UserId == UserId
                && row.GoogleId == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
                && (
                    row.SeriesId == null
                    || db.Events.Any(series => series.Id == row.SeriesId && series.GoogleId != null)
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

    // Keeps this app's version ("mine") or takes Google's ("google"). Taking Google's version first saves the local
    // one in the record history, so it can be undone.
    public async Task<bool> Resolve(string kind, string id, string keep, CancellationToken ct)
    {
        if (
            keep is not ("mine" or "google")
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
            Choose(keep, remoteGone, etag, now, row.GoogleId, (state, newTag, link, deleted) =>
            {
                row.SyncState = state;
                row.GoogleEtag = newTag ?? row.GoogleEtag;
                row.GoogleId = link ? row.GoogleId : null;
                if (deleted)
                {
                    row.DeletedUtc = now;
                }
            });
            if (keep == "google" && remoteGone)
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
            Choose(keep, remoteGone, etag, now, row.GoogleId, (state, newTag, link, deleted) =>
            {
                row.SyncState = state;
                row.GoogleEtag = newTag ?? row.GoogleEtag;
                row.GoogleId = link ? row.GoogleId : null;
                if (deleted)
                {
                    row.DeletedUtc = now;
                }
            });
            if (keep == "google" && remoteGone)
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

    // A list that was deleted here while Google still holds tasks in it. "google" brings the list back, so its tasks at
    // Google stay with it and the next read refreshes it. "mine" deletes the list at Google as well, tasks included,
    // on the next run.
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
        if (keep == "google")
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
            entry.LastError = ForceDelete;
            entry.RemoteJson = null;
            entry.UpdatedUtc = now;
        }
        await db.SaveChangesAsync(ct);
    }

    // "google" asks for Google's copy: the record waits to be pulled with an etag that no longer matches, so the next
    // read replaces it. When Google deleted the record, "google" deletes it here and "mine" keeps it as a local record.
    private static void Choose(
        string keep,
        bool remoteGone,
        string? etag,
        DateTimeOffset now,
        string? googleId,
        Action<string, string?, bool, bool> set
    )
    {
        if (keep == "google")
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
