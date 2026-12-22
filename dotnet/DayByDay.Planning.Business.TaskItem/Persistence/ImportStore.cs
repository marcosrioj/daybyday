using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// A manual import refuses as a whole when its result would pass a limit. The ongoing sync never refuses: it skips the
// new remote records that no longer fit and reports how many it left out.
internal enum ImportMode
{
    Manual,
    Sync,
}

// Copies what a provider holds into the local tables. Each remote record is found by the ID it was imported with, so
// running the import again only changes what changed there. A record with local edits that are not yet pushed is never
// overwritten.
internal sealed class ImportStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    UserLimits? limits = null
)
{
    internal const string NotConnected = "No account is connected, so nothing was read.";

    private const string Primary = "primary";

    private Guid UserId => user.UserId;

    private sealed class Tally
    {
        public int Created;
        public int Updated;
        public int Unchanged;
        public int Skipped;
        public List<string> Notes { get; } = [];

        // The places left for new tasks and events during an ongoing sync. Null means no limit.
        public int? TaskRoom;
        public int? EventRoom;
        public int OverTasks;
        public int OverEvents;

        public bool TakeTask()
        {
            if (TaskRoom is not { } left)
            {
                return true;
            }
            if (left <= 0)
            {
                OverTasks++;
                return false;
            }
            TaskRoom = left - 1;
            return true;
        }

        public bool TakeEvent()
        {
            if (EventRoom is not { } left)
            {
                return true;
            }
            if (left <= 0)
            {
                OverEvents++;
                return false;
            }
            EventRoom = left - 1;
            return true;
        }
    }

    private static string ConflictNote(IPlanningProvider provider) =>
        $"A record changed here and in {provider.Name}. Nothing was overwritten. Choose which version to keep.";

    // The report of an import when no provider is connected.
    public async Task<ImportReportDto> Nothing(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var counts = await Counts(db, ct);
        return new(false, counts, new(0, 0, 0, 0, 0, 0, 0), counts, 0, 0, 0, 0, [NotConnected]);
    }

    public async Task<ImportReportDto> Apply(
        IPlanningProvider provider,
        ImportData data,
        bool dryRun,
        CancellationToken ct,
        ImportMode mode = ImportMode.Manual
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // A pull counts under the same lock as the user's creates, so neither can pass a limit.
        var taskCap = limits?.Tasks ?? 0;
        var eventCap = limits?.Events ?? 0;
        if (taskCap > 0 || eventCap > 0)
        {
            await db.AcquireLock(PlanningQuota.Lock, UserId, ct);
        }
        var before = await Counts(db, ct);
        var now = clock.GetUtcNow();
        var tally = new Tally();
        if (mode == ImportMode.Sync)
        {
            tally.TaskRoom = taskCap > 0 ? Math.Max(0, taskCap - before.Tasks) : null;
            tally.EventRoom = eventCap > 0 ? Math.Max(0, eventCap - before.Events) : null;
        }
        await Lists(db, provider, data, now, tally, ct);
        await Tasks(db, provider, data, now, tally, ct);
        await Events(db, provider, data, now, tally, ct);
        await db.SaveChangesAsync(ct);
        var after = await Counts(db, ct);
        // A manual import is all or nothing. The transaction ends here without a commit, so nothing is kept.
        if (mode == ImportMode.Manual)
        {
            if (taskCap > 0 && after.Tasks > taskCap && after.Tasks > before.Tasks)
            {
                throw new ApiErrorException("task_limit", 409);
            }
            if (eventCap > 0 && after.Events > eventCap && after.Events > before.Events)
            {
                throw new ApiErrorException("event_limit", 409);
            }
        }
        else if (!dryRun && (taskCap > 0 || eventCap > 0))
        {
            // Never silent: what was left out is noted in the run and kept for the sync status.
            if (tally.OverTasks > 0)
            {
                tally.Notes.Add(
                    $"{tally.OverTasks} {provider.Name} task(s) were not copied because you reached your limit of {taskCap} tasks."
                );
            }
            if (tally.OverEvents > 0)
            {
                tally.Notes.Add(
                    $"{tally.OverEvents} {provider.Name} event(s) were not copied because you reached your limit of {eventCap} events."
                );
            }
            await Over(SyncCursors.OverLimitTasks, tally.OverTasks);
            await Over(SyncCursors.OverLimitEvents, tally.OverEvents);
            await db.SaveChangesAsync(ct);
        }
        if (dryRun)
        {
            await transaction.RollbackAsync(ct);
            tally.Notes.Add("Dry run: nothing was saved.");
        }
        else
        {
            await transaction.CommitAsync(ct);
        }
        return new(
            true,
            before,
            Remote(data),
            after,
            tally.Created,
            tally.Updated,
            tally.Unchanged,
            tally.Skipped,
            tally.Notes.ToArray()
        );

        Task Over(string name, int count) =>
            SyncCursors.Put(
                db,
                UserId,
                provider.Id,
                name,
                count.ToString(CultureInfo.InvariantCulture),
                now,
                ct
            );
    }

    public async Task<SyncStatusDto> Status(bool connected, CancellationToken ct)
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
            connected,
            all.Max(row => row.Last),
            Of(SyncStates.Synced),
            Of(SyncStates.PendingPush),
            Of(SyncStates.PendingPull),
            Of(SyncStates.Conflict),
            Of(SyncStates.LocalOnly),
            false,
            waiting.Length,
            truncated,
            waiting.Length > 0 ? waiting[0].NextAttemptUtc : null,
            waiting.Length > 0 ? waiting[0].LastError : null,
            pulled,
            Over(SyncCursors.OverLimitTasks),
            Over(SyncCursors.OverLimitEvents)
        );
    }

    // ---- counts ----

    private async Task<ImportCountsDto> Counts(PlanningDbContext db, CancellationToken ct)
    {
        var tasks = db.Tasks.AsNoTracking().Where(row => row.UserId == UserId && row.DeletedUtc == null);
        var events = db.Events.AsNoTracking().Where(row => row.UserId == UserId && row.DeletedUtc == null);
        return new(
            await db.TaskLists.CountAsync(row => row.UserId == UserId && row.DeletedUtc == null, ct),
            await tasks.CountAsync(ct),
            await tasks.CountAsync(row => row.ParentId != null, ct),
            await tasks.CountAsync(row => !row.Completed, ct),
            await events.CountAsync(row => row.SeriesId == null, ct),
            await events.CountAsync(row => row.RecurrenceRule != null, ct),
            await events.CountAsync(row => row.SeriesId != null, ct)
        );
    }

    private static ImportCountsDto Remote(ImportData data)
    {
        var live = data.Events.Where(item => !item.Cancelled).ToArray();
        return new(
            data.Lists.Length,
            data.Tasks.Length,
            data.Tasks.Count(task => task.ParentId != null),
            data.Tasks.Count(task => !task.Completed),
            live.Count(item => item.SeriesId == null),
            live.Count(item => item.RecurrenceRule != null),
            data.Events.Count(item => item.SeriesId != null)
        );
    }

    // A record that waits to be pulled takes the remote copy like a synced one. One with an edit that was never pushed
    // keeps it, and is compared by its etag instead.
    private static bool Applies(string state) => state is SyncStates.Synced or SyncStates.PendingPull;

    private static bool Unpushed(string state) => state is SyncStates.PendingPush or SyncStates.Conflict;

    // ---- lists ----

    private async Task Lists(
        PlanningDbContext db,
        IPlanningProvider provider,
        ImportData data,
        DateTimeOffset now,
        Tally tally,
        CancellationToken ct
    )
    {
        var existing = await db
            .TaskLists.Where(row =>
                row.UserId == UserId && row.Provider == provider.Id && row.ExternalId != null
            )
            .ToDictionaryAsync(row => row.ExternalId!, ct);
        for (var index = 0; index < data.Lists.Length; index++)
        {
            var list = data.Lists[index];
            if (!existing.TryGetValue(list.Id, out var row))
            {
                db.TaskLists.Add(
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = UserId,
                        Title = list.Title,
                        Position = index,
                        Version = 1,
                        CreatedUtc = now,
                        UpdatedUtc = now,
                        Provider = provider.Id,
                        ExternalId = list.Id,
                        SyncState = SyncStates.Synced,
                        LastSyncedUtc = now,
                    }
                );
                tally.Created++;
            }
            else if (row.DeletedUtc != null || !Applies(row.SyncState))
            {
                tally.Skipped++;
            }
            else if (row.Title == list.Title && row.Position == index)
            {
                row.SyncState = SyncStates.Synced;
                tally.Unchanged++;
            }
            else
            {
                row.Title = list.Title;
                row.Position = index;
                row.Version++;
                row.UpdatedUtc = now;
                row.LastSyncedUtc = now;
                tally.Updated++;
            }
        }
    }

    // ---- tasks ----

    private async Task Tasks(
        PlanningDbContext db,
        IPlanningProvider provider,
        ImportData data,
        DateTimeOffset now,
        Tally tally,
        CancellationToken ct
    )
    {
        await db.SaveChangesAsync(ct);
        var lists = await db
            .TaskLists.Where(row =>
                row.UserId == UserId && row.Provider == provider.Id && row.ExternalId != null
            )
            .ToDictionaryAsync(row => row.ExternalId!, row => row.Id, ct);
        var existing = await db
            .Tasks.Where(row => row.UserId == UserId && row.Provider == provider.Id && row.ExternalId != null)
            .ToDictionaryAsync(row => row.ExternalId!, ct);
        var ids = existing.ToDictionary(pair => pair.Key, pair => pair.Value.Id);
        foreach (var task in data.Tasks)
        {
            ids.TryAdd(task.Id, Guid.NewGuid());
        }
        var positions = new Dictionary<string, int>();
        // A parent before its subtasks keeps the foreign keys valid in one save.
        foreach (var task in data.Tasks.OrderBy(item => item.ParentId != null))
        {
            var position = positions[task.ListId] = positions.GetValueOrDefault(task.ListId) + 1;
            if (!lists.TryGetValue(task.ListId, out var listId))
            {
                tally.Skipped++;
                continue;
            }
            var parent =
                task.ParentId != null && ids.TryGetValue(task.ParentId, out var parentId)
                    ? parentId
                    : (Guid?)null;
            if (!existing.TryGetValue(task.Id, out var row))
            {
                // A parent that did not fit leaves no room for its subtasks either, because they are created after it.
                if (!tally.TakeTask())
                {
                    tally.Skipped++;
                    continue;
                }
                var created = NewTask(provider, task, ids[task.Id], listId, parent, position, now);
                db.Tasks.Add(created);
                existing[task.Id] = created;
                tally.Created++;
            }
            else if (row.DeletedUtc != null && !Unpushed(row.SyncState))
            {
                tally.Skipped++;
            }
            else if (Unpushed(row.SyncState))
            {
                tally.Skipped++;
                if (row.ExternalEtag != task.Etag)
                {
                    row.SyncState = SyncStates.Conflict;
                    await SyncQueues.Conflict(
                        db,
                        UserId,
                        provider.Id,
                        SyncQueues.Task,
                        row.Id,
                        PlanningJson.Write(task),
                        SyncQueues.BothSides,
                        now,
                        ct
                    );
                    tally.Notes.Add(ConflictNote(provider));
                }
            }
            else if (row.ExternalEtag == task.Etag)
            {
                row.SyncState = SyncStates.Synced;
                // The links are the provider's. A copy made before one of them was read takes it now.
                if (PlanningJson.Links(row.LinksJson).SequenceEqual(task.Links))
                {
                    tally.Unchanged++;
                    continue;
                }
                row.LinksJson = PlanningJson.Write(task.Links);
                row.Version++;
                row.UpdatedUtc = now;
                tally.Updated++;
            }
            else
            {
                var whole = row.Description;
                var truncated = row.PushTruncated;
                // A record that waited to be pulled is replaced by the remote copy. The local copy stays in its
                // history, so the replacement can be undone.
                var before =
                    row.SyncState == SyncStates.PendingPull
                        ? TaskStore.Snapshot(
                            row,
                            await db
                                .TaskItems.AsNoTracking()
                                .Where(item => item.TaskId == row.Id)
                                .ToArrayAsync(ct)
                        )
                        : null;
                Fill(row, task, listId, parent, position, now);
                row.PushTruncated = SyncQueues.KeepsFullText(
                    truncated,
                    whole,
                    task.Description,
                    provider.MaxDescription
                );
                if (row.PushTruncated)
                {
                    row.Description = whole;
                }
                row.Version++;
                row.UpdatedUtc = now;
                if (before != null)
                {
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
                        TaskStore.Snapshot(
                            row,
                            await db
                                .TaskItems.AsNoTracking()
                                .Where(item => item.TaskId == row.Id)
                                .ToArrayAsync(ct)
                        ),
                        now
                    );
                }
                tally.Updated++;
            }
        }
        var seen = data.Tasks.Select(task => task.Id).ToHashSet(StringComparer.Ordinal);
        var gone = existing.Count(pair => !seen.Contains(pair.Key) && pair.Value.DeletedUtc == null);
        if (gone > 0)
        {
            tally.Notes.Add(
                $"{gone} imported task(s) are no longer in {provider.Name}. They stay here until you delete them."
            );
        }
    }

    private TaskEntry NewTask(
        IPlanningProvider provider,
        TaskDto task,
        Guid id,
        Guid listId,
        Guid? parent,
        long position,
        DateTimeOffset now
    )
    {
        var row = new TaskEntry
        {
            Id = id,
            UserId = UserId,
            Title = "",
            Description = "",
            RemindersJson = "[]",
            LinksJson = "[]",
            Source = "import",
            SyncState = SyncStates.Synced,
            CreatedUtc = task.CreatedUtc ?? task.UpdatedUtc ?? now,
            UpdatedUtc = now,
            Version = 1,
            Provider = provider.Id,
            ExternalId = task.Id,
        };
        Fill(row, task, listId, parent, position, now);
        return row;
    }

    // A repeat rule belongs to this app. A provider's plain task never sets or clears it.
    private static void Fill(
        TaskEntry row,
        TaskDto task,
        Guid listId,
        Guid? parent,
        long position,
        DateTimeOffset now
    )
    {
        row.ListId = listId;
        row.ParentId = parent;
        row.Title = task.Title;
        row.Description = task.Description;
        row.DueDate = task.DueDate;
        row.Deadline = task.Deadline;
        row.Completed = task.Completed;
        row.CompletedUtc = task.Completed ? task.CompletedUtc ?? task.UpdatedUtc ?? now : null;
        row.Position = position;
        row.ReadOnly = task.ReadOnly;
        row.LinksJson = PlanningJson.Write(task.Links);
        row.WebLink = task.WebLink;
        row.ExternalEtag = task.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
    }

    // ---- events ----

    private async Task Events(
        PlanningDbContext db,
        IPlanningProvider provider,
        ImportData data,
        DateTimeOffset now,
        Tally tally,
        CancellationToken ct
    )
    {
        if (data.Events.Length == 0)
        {
            return;
        }
        var zone = data.Events.Select(item => item.Start?.Zone).FirstOrDefault(value => value != null)
            ?? "UTC";
        var calendar = await db.Calendars.FirstOrDefaultAsync(
            row => row.UserId == UserId && row.Primary && row.DeletedUtc == null,
            ct
        );
        if (calendar == null)
        {
            calendar = new()
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                Title = "Calendar",
                Zone = zone,
                Primary = true,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
                SyncState = SyncStates.Synced,
                LastSyncedUtc = now,
                Provider = provider.Id,
                ExternalId = Primary,
            };
            db.Calendars.Add(calendar);
        }
        else if (calendar.ExternalId == null)
        {
            calendar.Provider = provider.Id;
            calendar.ExternalId = Primary;
            calendar.SyncState = SyncStates.Synced;
            calendar.LastSyncedUtc = now;
            calendar.Version++;
            calendar.UpdatedUtc = now;
        }
        await db.SaveChangesAsync(ct);
        var existing = await db
            .Events.Where(row =>
                row.UserId == UserId && row.Provider == provider.Id && row.ExternalId != null
            )
            .ToDictionaryAsync(row => row.ExternalId!, ct);
        var ids = existing.ToDictionary(pair => pair.Key, pair => pair.Value.Id);
        foreach (var item in data.Events)
        {
            ids.TryAdd(item.Id, Guid.NewGuid());
        }
        // The user can remove a meeting link here, so the older copies take theirs in one pull and never again.
        var linked = await db.SyncCursors.AnyAsync(
            row =>
                row.UserId == UserId && row.Provider == provider.Id && row.Name == SyncCursors.MeetingLinks,
            ct
        );
        if (!linked)
        {
            await SyncCursors.Put(db, UserId, provider.Id, SyncCursors.MeetingLinks, "1", now, ct);
        }
        var masters = data.Events.ToDictionary(item => item.Id, StringComparer.Ordinal);
        // New series and events that did not fit the limit. Their exceptions are left out with them.
        var left = new HashSet<string>(StringComparer.Ordinal);
        // A series before its exceptions keeps the foreign keys valid in one save.
        foreach (var item in data.Events.OrderBy(item => item.SeriesId != null))
        {
            existing.TryGetValue(item.Id, out var row);
            if (item.Cancelled && item.SeriesId == null)
            {
                if (row is { DeletedUtc: null, SyncState: SyncStates.Synced })
                {
                    row.DeletedUtc = now;
                    row.Version++;
                    row.UpdatedUtc = now;
                    tally.Updated++;
                }
                continue;
            }
            Guid? series = null;
            RemoteEvent? master = null;
            if (item.SeriesId != null)
            {
                if (left.Contains(item.SeriesId))
                {
                    tally.OverEvents++;
                    tally.Skipped++;
                    continue;
                }
                if (
                    !ids.TryGetValue(item.SeriesId, out var seriesId)
                    || !masters.TryGetValue(item.SeriesId, out master)
                )
                {
                    tally.Skipped++;
                    continue;
                }
                series = seriesId;
            }
            if (row != null && Unpushed(row.SyncState))
            {
                tally.Skipped++;
                if (row.ExternalEtag != item.Etag)
                {
                    row.SyncState = SyncStates.Conflict;
                    await SyncQueues.Conflict(
                        db,
                        UserId,
                        provider.Id,
                        SyncQueues.Event,
                        row.Id,
                        PlanningJson.Write(item),
                        SyncQueues.BothSides,
                        now,
                        ct
                    );
                    tally.Notes.Add(ConflictNote(provider));
                }
                continue;
            }
            if (row != null && (row.DeletedUtc != null || !Applies(row.SyncState)))
            {
                tally.Skipped++;
                continue;
            }
            if (row != null && row.ExternalEtag == item.Etag)
            {
                row.SyncState = SyncStates.Synced;
                if (linked || row.MeetingLink != null || JoinLink(item) is not { } link)
                {
                    tally.Unchanged++;
                    continue;
                }
                row.MeetingLink = link;
                row.Version++;
                row.UpdatedUtc = now;
                tally.Updated++;
                continue;
            }
            var isNew = row == null;
            row ??= new EventEntry
            {
                Id = ids[item.Id],
                UserId = UserId,
                CalendarId = calendar.Id,
                Title = "",
                Description = "",
                Location = "",
                Visibility = "default",
                Transparency = "opaque",
                ReminderMode = "default",
                RemindersJson = "[]",
                AttendeesJson = "[]",
                Source = "import",
                SyncState = SyncStates.Synced,
                Version = 0,
                CreatedUtc = item.CreatedUtc ?? now,
                UpdatedUtc = now,
                Provider = provider.Id,
                ExternalId = item.Id,
            };
            var whole = row.Description;
            var truncated = row.PushTruncated;
            var before = !isNew && row.SyncState == SyncStates.PendingPull ? EventStore.Snapshot(row) : null;
            if (!Fill(row, item, series, master, calendar, now))
            {
                tally.Skipped++;
                continue;
            }
            row.PushTruncated = SyncQueues.KeepsFullText(
                truncated,
                whole,
                row.Description,
                provider.MaxDescription
            );
            if (row.PushTruncated)
            {
                row.Description = whole;
            }
            row.Version++;
            row.UpdatedUtc = now;
            if (isNew)
            {
                // A repeat occurrence never counts against the limit. Everything else that is new does.
                if (item.SeriesId == null && !tally.TakeEvent())
                {
                    tally.Skipped++;
                    left.Add(item.Id);
                    continue;
                }
                db.Events.Add(row);
                existing[item.Id] = row;
                tally.Created++;
            }
            else
            {
                if (before != null)
                {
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
                tally.Updated++;
            }
        }
        var seen = data.Events.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var gone = existing.Count(pair => !seen.Contains(pair.Key) && pair.Value.DeletedUtc == null);
        if (gone > 0)
        {
            tally.Notes.Add(
                $"{gone} imported event(s) are no longer in {provider.Name}. They stay here until you delete them."
            );
        }
    }

    // Many meetings have their link only in the place or the text.
    private static string? JoinLink(RemoteEvent item) =>
        item.MeetingLink ?? MeetingLinks.Find(item.Location, item.Description);

    private static bool Fill(
        EventEntry row,
        RemoteEvent item,
        Guid? series,
        RemoteEvent? master,
        CalendarEntry calendar,
        DateTimeOffset now
    )
    {
        var timed = item.Start?.Utc != null;
        if (item.Start == null || item.End == null || (item.Start.Date == null && !timed))
        {
            // A cancelled occurrence has no times of its own. It takes the series' length at its original start.
            return item.Cancelled
                && series != null
                && master is { Start: not null, End: not null }
                && FillCancelled(row, item, series.Value, master, calendar, now);
        }
        row.CalendarId = calendar.Id;
        row.Title = item.Title;
        row.Description = item.Description;
        row.Location = item.Location;
        row.StartUtc = timed ? item.Start.Utc : null;
        row.EndUtc = timed ? item.End.Utc : null;
        row.StartDate = timed ? null : item.Start.Date;
        row.EndDate = timed ? null : item.End.Date;
        row.Zone = timed ? item.Start.Zone ?? master?.Start?.Zone ?? calendar.Zone : null;
        row.RecurrenceRule = series == null ? item.RecurrenceRule : null;
        row.SeriesId = series;
        row.OriginalStartUtc = series != null ? item.OriginalStart?.Utc : null;
        row.OriginalStartDate = series != null ? item.OriginalStart?.Date : null;
        row.Cancelled = item.Cancelled;
        row.Visibility = item.Visibility;
        row.Transparency = item.Transparency;
        row.ColorId = item.ColorId;
        row.ReminderMode = item.ReminderMode;
        row.RemindersJson = PlanningJson.Write(item.Reminders);
        row.AttendeesJson = PlanningJson.Write(item.Attendees);
        // A link set here is never sent, so a provider without one says nothing about it.
        row.MeetingLink = JoinLink(item) ?? row.MeetingLink;
        row.WebLink = item.WebLink;
        row.Completed = item.Completed;
        row.ReadOnly = item.ReadOnly;
        row.ExternalEtag = item.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
        return series != null ? row.OriginalStartUtc != null || row.OriginalStartDate != null
            : timed ? row.EndUtc != null
            : row.EndDate != null;
    }

    private static bool FillCancelled(
        EventEntry row,
        RemoteEvent item,
        Guid series,
        RemoteEvent master,
        CalendarEntry calendar,
        DateTimeOffset now
    )
    {
        var keyUtc = item.OriginalStart?.Utc;
        var keyDate = item.OriginalStart?.Date;
        if ((keyUtc == null) == (keyDate == null))
        {
            return false;
        }
        row.CalendarId = calendar.Id;
        row.Title = master.Title;
        row.Description = master.Description;
        row.Location = master.Location;
        row.StartUtc = keyUtc;
        row.EndUtc = keyUtc + (master.End!.Utc!.Value - master.Start!.Utc!.Value);
        row.StartDate = keyDate;
        row.EndDate = keyDate?.AddDays(master.End.Date!.Value.DayNumber - master.Start.Date!.Value.DayNumber);
        row.Zone = keyUtc != null ? master.Start.Zone ?? calendar.Zone : null;
        row.SeriesId = series;
        row.OriginalStartUtc = keyUtc;
        row.OriginalStartDate = keyDate;
        row.Cancelled = true;
        row.ExternalEtag = item.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
        return true;
    }
}
