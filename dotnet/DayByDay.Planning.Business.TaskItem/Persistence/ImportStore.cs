using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// A manual import refuses as a whole when a member's result would pass a limit. The ongoing sync never refuses: it skips
// the new Google records that no longer fit and reports how many it left out.
internal enum ImportMode
{
    Manual,
    Sync,
}

// What one read of the connected Google account returned.
internal sealed record ImportData(
    GoogleTaskListDto[] Lists,
    GoogleTaskDto[] Tasks,
    IReadOnlyList<GoogleTaskOccurrences.ScheduledTask> Recurring,
    GoogleEvent[] Events
);

// Copies Google Tasks and Google Calendar into the local tables. Each Google record is found by the ID it was imported
// with, so running the import again only changes what Google changed. A record with local edits that are not yet
// pushed is never overwritten.
internal sealed class ImportStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    MemberLimits? limits = null
)
{
    private const string Mcp = "mcp/";

    // How many Google records the last pull left out because the member was at a limit. Each pull replaces them.
    internal const string OverLimitTasks = "over_limit_tasks";
    internal const string OverLimitEvents = "over_limit_events";

    private Guid UserId => user.UserId;

    private sealed class Tally
    {
        public int Created;
        public int Updated;
        public int Unchanged;
        public int Skipped;
        public List<string> Notes { get; } = [];

        // The places left for new tasks and events during an ongoing sync of a limited member. Null means no limit.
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

    private const string ConflictNote =
        "A record changed here and in Google. Nothing was overwritten. Choose which version to keep.";

    public async Task<ImportReportDto> Apply(
        ImportData? data,
        bool dryRun,
        CancellationToken ct,
        ImportMode mode = ImportMode.Manual
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // A limited member's pull counts under the same lock as their creates, so neither can pass the limit. The owner
        // is never limited and takes no lock.
        var taskCap = Cap(limits?.Tasks);
        var eventCap = Cap(limits?.Events);
        if (taskCap > 0 || eventCap > 0)
        {
            await db.AcquireLock(PlanningQuota.Lock, UserId, ct);
        }
        var before = await Counts(db, ct);
        if (data == null)
        {
            return new(
                false,
                before,
                Empty,
                before,
                0,
                0,
                0,
                0,
                ["Google is not connected, so nothing was read."]
            );
        }
        var now = clock.GetUtcNow();
        var tally = new Tally();
        if (mode == ImportMode.Sync)
        {
            tally.TaskRoom = taskCap > 0 ? Math.Max(0, taskCap - before.Tasks) : null;
            tally.EventRoom = eventCap > 0 ? Math.Max(0, eventCap - before.Events) : null;
        }
        await Lists(db, data, now, tally, ct);
        await Tasks(db, data, now, tally, ct);
        await Events(db, data, now, tally, ct);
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
                    $"{tally.OverTasks} Google task(s) were not copied because you reached your limit of {taskCap} tasks."
                );
            }
            if (tally.OverEvents > 0)
            {
                tally.Notes.Add(
                    $"{tally.OverEvents} Google event(s) were not copied because you reached your limit of {eventCap} events."
                );
            }
            await PutCursor(db, OverLimitTasks, tally.OverTasks, now, ct);
            await PutCursor(db, OverLimitEvents, tally.OverEvents, now, ct);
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
            Google(data),
            after,
            tally.Created,
            tally.Updated,
            tally.Unchanged,
            tally.Skipped,
            tally.Notes.ToArray()
        );
    }

    // The limit that applies to this user, or 0 for none. The owner and a limit of 0 are never limited.
    private int Cap(int? limit) => limit is > 0 && !UserRoles.IsOwner(UserId) ? limit.Value : 0;

    private async Task PutCursor(
        PlanningDbContext db,
        string name,
        int value,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var text = value.ToString(CultureInfo.InvariantCulture);
        var row = await db.SyncCursors.FirstOrDefaultAsync(
            item => item.UserId == UserId && item.Name == name,
            ct
        );
        if (row == null)
        {
            if (value > 0)
            {
                db.SyncCursors.Add(
                    new()
                    {
                        UserId = UserId,
                        Name = name,
                        Value = text,
                        UpdatedUtc = now,
                    }
                );
            }
        }
        else if (row.Value != text)
        {
            row.Value = text;
            row.UpdatedUtc = now;
        }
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
            .Where(row =>
                row.UserId == UserId
                && (row.Name == "last_pull" || row.Name == OverLimitTasks || row.Name == OverLimitEvents)
            )
            .ToDictionaryAsync(row => row.Name, row => row.Value, ct);
        var pulled = cursors.GetValueOrDefault("last_pull");
        int Over(string name) =>
            int.TryParse(cursors.GetValueOrDefault(name), CultureInfo.InvariantCulture, out var count)
                ? count
                : 0;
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
            DateTimeOffset.TryParse(pulled, out var at) ? at : null,
            Over(OverLimitTasks),
            Over(OverLimitEvents)
        );
    }

    private static readonly ImportCountsDto Empty = new(0, 0, 0, 0, 0, 0, 0);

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

    private static ImportCountsDto Google(ImportData data)
    {
        var live = data.Events.Where(item => item.Status != "cancelled").ToArray();
        var exceptions = data.Events.Count(item => item.RecurringEventId != null);
        return new(
            data.Lists.Length,
            data.Tasks.Length,
            data.Tasks.Count(task => task.ParentId != null),
            data.Tasks.Count(task => !task.Completed),
            live.Count(item => item.RecurringEventId == null),
            live.Count(item => item.Recurrence is { Length: > 0 }),
            exceptions
        );
    }

    // A record that waits to be pulled takes Google's copy like a synced one. One with an edit that was never pushed
    // keeps it, and is compared with Google by its etag instead.
    private static bool Applies(string state) => state is SyncStates.Synced or SyncStates.PendingPull;

    private static bool Unpushed(string state) => state is SyncStates.PendingPush or SyncStates.Conflict;

    // ---- lists ----

    private async Task Lists(
        PlanningDbContext db,
        ImportData data,
        DateTimeOffset now,
        Tally tally,
        CancellationToken ct
    )
    {
        var existing = await db
            .TaskLists.Where(row => row.UserId == UserId && row.GoogleId != null)
            .ToDictionaryAsync(row => row.GoogleId!, ct);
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
                        GoogleId = list.Id,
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
        ImportData data,
        DateTimeOffset now,
        Tally tally,
        CancellationToken ct
    )
    {
        await db.SaveChangesAsync(ct);
        var lists = await db
            .TaskLists.Where(row => row.UserId == UserId && row.GoogleId != null)
            .ToDictionaryAsync(row => row.GoogleId!, row => row.Id, ct);
        var existing = await db
            .Tasks.Where(row => row.UserId == UserId && row.GoogleId != null)
            .ToDictionaryAsync(row => row.GoogleId!, ct);
        var rules = Rules(data, tally, out var standalone);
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
            var rule = rules.GetValueOrDefault(task.Id);
            // Google Tasks has no repeat rule of its own, so a task created or repeated here keeps its local rule when
            // Google reports none.
            if (rule == null && existing.TryGetValue(task.Id, out var local) && local.Source != "import")
            {
                rule = local.RecurrenceRule;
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
                var created = NewTask(task, ids[task.Id], listId, parent, position, rule, now);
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
                if (row.GoogleEtag != task.Etag)
                {
                    row.SyncState = SyncStates.Conflict;
                    await SyncQueues.Conflict(
                        db,
                        UserId,
                        SyncQueues.Task,
                        row.Id,
                        PlanningJson.Write(task),
                        SyncQueues.BothSides,
                        now,
                        ct
                    );
                    tally.Notes.Add(ConflictNote);
                }
            }
            else if (row.GoogleEtag == task.Etag && row.RecurrenceRule == rule)
            {
                row.SyncState = SyncStates.Synced;
                tally.Unchanged++;
            }
            else
            {
                var whole = row.Description;
                var truncated = row.PushTruncated;
                // A record that waited to be pulled is replaced by Google's copy. The local copy stays in its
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
                Fill(row, task, listId, parent, position, rule, now);
                row.PushTruncated = SyncQueues.KeepsFullText(truncated, whole, task.Description);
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
        foreach (var series in standalone)
        {
            await Standalone(db, series, lists, data, now, tally, ct);
        }
        var seen = data.Tasks.Select(task => task.Id).ToHashSet(StringComparer.Ordinal);
        var gone = existing.Count(pair =>
            !pair.Key.StartsWith(Mcp, StringComparison.Ordinal)
            && !seen.Contains(pair.Key)
            && pair.Value.DeletedUtc == null
        );
        if (gone > 0)
        {
            tally.Notes.Add(
                $"{gone} imported task(s) are no longer in Google. They stay here until you delete them."
            );
        }
    }

    private TaskEntry NewTask(
        GoogleTaskDto task,
        Guid id,
        Guid listId,
        Guid? parent,
        long position,
        string? rule,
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
            GoogleId = task.Id,
        };
        Fill(row, task, listId, parent, position, rule, now);
        return row;
    }

    private static void Fill(
        TaskEntry row,
        GoogleTaskDto task,
        Guid listId,
        Guid? parent,
        long position,
        string? rule,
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
        row.RecurrenceRule = rule;
        row.ReadOnly = task.ReadOnly;
        row.LinksJson = PlanningJson.Write(task.Links);
        row.WebLink = task.WebLink;
        row.GoogleEtag = task.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
    }

    internal sealed record Series(
        string Id,
        string Title,
        string? ListId,
        string Rule,
        DateOnly First,
        string Description,
        bool Completed
    );

    // Google's repeating-task service names tasks differently from the Tasks API, so a series is matched to its
    // current task by list, title and scheduled date. One that matches nothing becomes its own local task.
    private static Dictionary<string, string> Rules(ImportData data, Tally tally, out List<Series> standalone)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        standalone = [];
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in data.Recurring.Where(row => row.Rule != null).GroupBy(row => row.Occurrence.Id))
        {
            var first = group.First();
            var rule = first.Rule!.ToRule();
            if (rule == null)
            {
                tally.Notes.Add(
                    $"The repeating task \"{first.Occurrence.Title}\" uses a schedule this app cannot repeat, so it was left out."
                );
                continue;
            }
            var dates = group.Select(row => row.Occurrence.ScheduledDate).ToHashSet();
            var match = data.Tasks.FirstOrDefault(task =>
                !task.Completed
                && task.ParentId == null
                && !claimed.Contains(task.Id)
                && task.Title == first.Occurrence.Title
                && task.DueDate is { } due
                && dates.Contains(due)
                && (first.TaskListId == null || task.ListId == first.TaskListId)
            );
            if (match != null)
            {
                claimed.Add(match.Id);
                result[match.Id] = rule;
            }
            else
            {
                standalone.Add(
                    new(
                        first.Occurrence.Id,
                        first.Occurrence.Title,
                        first.TaskListId,
                        rule,
                        dates.Min(),
                        first.Description,
                        first.Occurrence.Completed
                    )
                );
            }
        }
        return result;
    }

    private async Task Standalone(
        PlanningDbContext db,
        Series series,
        Dictionary<string, Guid> lists,
        ImportData data,
        DateTimeOffset now,
        Tally tally,
        CancellationToken ct
    )
    {
        var listId =
            series.ListId != null && lists.TryGetValue(series.ListId, out var named) ? named
            : data.Lists.Length > 0 && lists.TryGetValue(data.Lists[0].Id, out var first) ? first
            : Guid.Empty;
        if (listId == Guid.Empty)
        {
            tally.Skipped++;
            return;
        }
        var key = series.Id.StartsWith(Mcp, StringComparison.Ordinal) ? series.Id : Mcp + series.Id;
        var row = await db.Tasks.FirstOrDefaultAsync(
            item => item.UserId == UserId && item.GoogleId == key,
            ct
        );
        if (row == null)
        {
            if (!tally.TakeTask())
            {
                tally.Skipped++;
                return;
            }
            db.Tasks.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = UserId,
                    ListId = listId,
                    Title = series.Title,
                    Description = series.Description,
                    DueDate = series.First,
                    Completed = series.Completed,
                    CompletedUtc = series.Completed ? now : null,
                    Position = 1_000_000,
                    RecurrenceRule = series.Rule,
                    RemindersJson = "[]",
                    LinksJson = "[]",
                    Source = "import",
                    Version = 1,
                    CreatedUtc = now,
                    UpdatedUtc = now,
                    GoogleId = key,
                    SyncState = SyncStates.Synced,
                    LastSyncedUtc = now,
                }
            );
            tally.Created++;
            return;
        }
        if (row.SyncState != SyncStates.Synced || row.DeletedUtc != null)
        {
            tally.Skipped++;
        }
        else if (row.RecurrenceRule == series.Rule && row.Title == series.Title)
        {
            tally.Unchanged++;
        }
        else
        {
            row.Title = series.Title;
            row.RecurrenceRule = series.Rule;
            row.Version++;
            row.UpdatedUtc = now;
            row.LastSyncedUtc = now;
            tally.Updated++;
        }
    }

    // ---- events ----

    private async Task Events(
        PlanningDbContext db,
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
        var zone = data.Events.Select(item => item.Start?.TimeZone).FirstOrDefault(value => value != null)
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
                GoogleId = "primary",
            };
            db.Calendars.Add(calendar);
        }
        else if (calendar.GoogleId == null)
        {
            calendar.GoogleId = "primary";
            calendar.SyncState = SyncStates.Synced;
            calendar.LastSyncedUtc = now;
            calendar.Version++;
            calendar.UpdatedUtc = now;
        }
        await db.SaveChangesAsync(ct);
        var existing = await db
            .Events.Where(row => row.UserId == UserId && row.GoogleId != null)
            .ToDictionaryAsync(row => row.GoogleId!, ct);
        var ids = existing.ToDictionary(pair => pair.Key, pair => pair.Value.Id);
        foreach (var item in data.Events)
        {
            ids.TryAdd(item.Id, Guid.NewGuid());
        }
        var masters = data.Events.ToDictionary(item => item.Id, StringComparer.Ordinal);
        // New series and events that did not fit a member's limit. Their exceptions are left out with them.
        var left = new HashSet<string>(StringComparer.Ordinal);
        // A series before its exceptions keeps the foreign keys valid in one save.
        foreach (var item in data.Events.OrderBy(item => item.RecurringEventId != null))
        {
            existing.TryGetValue(item.Id, out var row);
            if (item.Status == "cancelled" && item.RecurringEventId == null)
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
            GoogleEvent? master = null;
            if (item.RecurringEventId != null)
            {
                if (left.Contains(item.RecurringEventId))
                {
                    tally.OverEvents++;
                    tally.Skipped++;
                    continue;
                }
                if (
                    !ids.TryGetValue(item.RecurringEventId, out var seriesId)
                    || !masters.TryGetValue(item.RecurringEventId, out master)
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
                if (row.GoogleEtag != item.Etag)
                {
                    row.SyncState = SyncStates.Conflict;
                    await SyncQueues.Conflict(
                        db,
                        UserId,
                        SyncQueues.Event,
                        row.Id,
                        PlanningJson.Write(item),
                        SyncQueues.BothSides,
                        now,
                        ct
                    );
                    tally.Notes.Add(ConflictNote);
                }
                continue;
            }
            if (row != null && (row.DeletedUtc != null || !Applies(row.SyncState)))
            {
                tally.Skipped++;
                continue;
            }
            if (row != null && row.GoogleEtag == item.Etag)
            {
                row.SyncState = SyncStates.Synced;
                tally.Unchanged++;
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
                CreatedUtc = item.Created ?? now,
                UpdatedUtc = now,
                GoogleId = item.Id,
            };
            var whole = row.Description;
            var truncated = row.PushTruncated;
            var before = !isNew && row.SyncState == SyncStates.PendingPull ? EventStore.Snapshot(row) : null;
            if (!Fill(row, item, series, master, calendar, now))
            {
                tally.Skipped++;
                continue;
            }
            row.PushTruncated = SyncQueues.KeepsFullText(truncated, whole, row.Description);
            if (row.PushTruncated)
            {
                row.Description = whole;
            }
            row.Version++;
            row.UpdatedUtc = now;
            if (isNew)
            {
                // A repeat occurrence never counts against the limit. Everything else that is new does.
                if (item.RecurringEventId == null && !tally.TakeEvent())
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
                $"{gone} imported event(s) are no longer in Google. They stay here until you delete them."
            );
        }
    }

    private static bool Fill(
        EventEntry row,
        GoogleEvent item,
        Guid? series,
        GoogleEvent? master,
        CalendarEntry calendar,
        DateTimeOffset now
    )
    {
        var timed = item.Start?.DateTime != null;
        if (item.Start == null || item.End == null || (item.Start.Date == null && !timed))
        {
            // A cancelled occurrence has no times of its own. It takes the series' length at its original start.
            if (item.Status != "cancelled" || series == null || master?.Start == null || master.End == null)
            {
                return false;
            }
            return FillCancelled(row, item, series.Value, master, calendar, now);
        }
        row.CalendarId = calendar.Id;
        row.Title = item.Summary ?? "";
        row.Description = item.Description ?? "";
        row.Location = item.Location ?? "";
        row.StartUtc = timed ? item.Start.DateTime!.Value.ToUniversalTime() : null;
        row.EndUtc = timed ? item.End.DateTime?.ToUniversalTime() : null;
        row.StartDate = timed ? null : item.Start.Date;
        row.EndDate = timed ? null : item.End.Date;
        row.Zone = timed ? item.Start.TimeZone ?? master?.Start?.TimeZone ?? calendar.Zone : null;
        row.RecurrenceRule = series == null ? Rule(item.Recurrence) : null;
        row.SeriesId = series;
        row.OriginalStartUtc = series != null ? item.OriginalStartTime?.DateTime?.ToUniversalTime() : null;
        row.OriginalStartDate = series != null ? item.OriginalStartTime?.Date : null;
        row.Cancelled = item.Status == "cancelled";
        row.Visibility = item.Visibility ?? "default";
        row.Transparency = item.Transparency ?? "opaque";
        row.ColorId = item.ColorId;
        row.ReminderMode = item.Reminders?.Mode ?? "default";
        row.RemindersJson = PlanningJson.Write(item.Reminders?.Overrides ?? []);
        row.AttendeesJson = PlanningJson.Write(Attendees(item));
        row.MeetingLink = GoogleLink.ToGoogle(item.HangoutLink);
        row.WebLink = GoogleLink.ToGoogle(item.HtmlLink);
        row.Completed =
            item.ExtendedProperties?.Private?.GetValueOrDefault(GoogleEvent.CompletionKey) == item.Id;
        row.ReadOnly =
            item.Locked || item.Organizer is not { Self: true } || item.EventType is not (null or "default");
        row.GoogleEtag = item.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
        return series != null ? row.OriginalStartUtc != null || row.OriginalStartDate != null
            : timed ? row.EndUtc != null
            : row.EndDate != null;
    }

    private static bool FillCancelled(
        EventEntry row,
        GoogleEvent item,
        Guid series,
        GoogleEvent master,
        CalendarEntry calendar,
        DateTimeOffset now
    )
    {
        var keyUtc = item.OriginalStartTime?.DateTime?.ToUniversalTime();
        var keyDate = item.OriginalStartTime?.Date;
        if ((keyUtc == null) == (keyDate == null))
        {
            return false;
        }
        row.CalendarId = calendar.Id;
        row.Title = master.Summary ?? "";
        row.Description = master.Description ?? "";
        row.Location = master.Location ?? "";
        row.StartUtc = keyUtc;
        row.EndUtc = keyUtc + (master.End!.DateTime!.Value - master.Start!.DateTime!.Value);
        row.StartDate = keyDate;
        row.EndDate = keyDate?.AddDays(master.End.Date!.Value.DayNumber - master.Start.Date!.Value.DayNumber);
        row.Zone = keyUtc != null ? master.Start.TimeZone ?? calendar.Zone : null;
        row.SeriesId = series;
        row.OriginalStartUtc = keyUtc;
        row.OriginalStartDate = keyDate;
        row.Cancelled = true;
        row.GoogleEtag = item.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
        return true;
    }

    // The first RRULE line. Other lines such as EXDATE are removed occurrences, which arrive as cancelled exceptions.
    private static string? Rule(string[]? lines) =>
        lines?.FirstOrDefault(line => line.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase));

    private static CalendarAttendeeDto[] Attendees(GoogleEvent item) =>
        (item.Attendees ?? [])
            .Select(element =>
            {
                var email = element.TryGetProperty("email", out var mail) ? mail.GetString() : null;
                if (string.IsNullOrWhiteSpace(email) || email.Length > 320)
                {
                    return null;
                }
                var name = element.TryGetProperty("displayName", out var display)
                    ? display.GetString()
                    : null;
                var response = element.TryGetProperty("responseStatus", out var status)
                    ? status.GetString()
                    : null;
                var optional =
                    element.TryGetProperty("optional", out var flag)
                    && flag.ValueKind == System.Text.Json.JsonValueKind.True;
                return new CalendarAttendeeDto(
                    email.Trim().ToLowerInvariant(),
                    string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                    response is "accepted" or "declined" or "tentative" ? response : "needsAction",
                    optional
                );
            })
            .OfType<CalendarAttendeeDto>()
            .DistinctBy(attendee => attendee.Email)
            .Take(200)
            .ToArray();
}
