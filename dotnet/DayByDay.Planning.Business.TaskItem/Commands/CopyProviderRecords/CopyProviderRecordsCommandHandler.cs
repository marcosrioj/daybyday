using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.CopyProviderRecords;

// Copies what a provider holds into the local tables. Each remote record is found by the ID it was imported with, so
// running the import again only changes what changed there. A record with local edits that are not yet pushed is never
// overwritten.
internal sealed class CopyProviderRecordsCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    UserLimits? limits = null
) : IRequestHandler<CopyProviderRecordsCommand, ImportReportDto>
{
    private const string Primary = "primary";

    private Guid UserId => user.UserId;

    public async Task<ImportReportDto> Handle(CopyProviderRecordsCommand command, CancellationToken ct)
    {
        var (provider, data, dryRun, mode) = command;
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // A pull counts under the same lock as the user's creates, so neither can pass a limit.
        var taskCap = limits?.Tasks ?? 0;
        var eventCap = limits?.Events ?? 0;
        if (taskCap > 0 || eventCap > 0)
        {
            await db.AcquireLock(PlanningQuota.Lock, UserId, ct);
        }
        var before = await PlanningCounts.Read(db, UserId, ct);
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
        var after = await PlanningCounts.Read(db, UserId, ct);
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

    private static string ConflictNote(IPlanningProvider provider) =>
        $"A record changed here and in {provider.Name}. Nothing was overwritten. Choose which version to keep.";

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
            else if (row.DeletedUtc != null || !SyncRules.TakesRemote(row.SyncState))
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
        var positions = new Dictionary<string, int>();
        var parents = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var task in data.Tasks)
        {
            parents[task.Id] = task.ParentId;
        }
        // A parent before its subtasks, so each of them finds it here. The provider may hold more than one level.
        foreach (var task in data.Tasks.OrderBy(item => Depth(parents, item.ParentId)))
        {
            var position = positions[task.ListId] = positions.GetValueOrDefault(task.ListId) + 1;
            if (!lists.TryGetValue(task.ListId, out var listId))
            {
                tally.Skipped++;
                continue;
            }
            var above = task.ParentId == null ? null : existing.GetValueOrDefault(task.ParentId);
            var parent = above?.Id;
            // A subtask is in the list of its task here, which can have moved here and not there yet.
            listId = above?.ListId ?? listId;
            existing.TryGetValue(task.Id, out var row);
            if (row is { ParentId: not null } && row.ParentId == parent && row.ListId != listId)
            {
                row.ListId = listId;
                row.Version++;
                row.UpdatedUtc = now;
            }
            if (row == null)
            {
                // A parent that did not fit leaves no room for its subtasks either, because they are created after it.
                if (!tally.TakeTask())
                {
                    tally.Skipped++;
                    continue;
                }
                var created = RemoteRows.NewTask(
                    UserId,
                    provider.Id,
                    task,
                    Guid.NewGuid(),
                    listId,
                    parent,
                    position,
                    now
                );
                db.Tasks.Add(created);
                existing[task.Id] = created;
                tally.Created++;
            }
            else if (row.DeletedUtc != null && !SyncRules.Unpushed(row.SyncState))
            {
                tally.Skipped++;
            }
            else if (SyncRules.Unpushed(row.SyncState))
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
                if (task.Links.Length == 0 || PlanningJson.Links(row.LinksJson).SequenceEqual(task.Links))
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
                RemoteRows.Fill(row, task, listId, parent, position, now);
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
        var gone = existing.Count(pair =>
            !seen.Contains(pair.Key) && pair.Value is { DeletedUtc: null, ExternalEtag: not null }
        );
        if (gone > 0)
        {
            tally.Notes.Add(
                $"{gone} imported task(s) are no longer in {provider.Name}. They stay here until you delete them."
            );
        }
    }

    private static int Depth(Dictionary<string, string?> parents, string? parent)
    {
        var depth = 0;
        while (parent != null && depth < parents.Count)
        {
            parent = parents.GetValueOrDefault(parent);
            depth++;
        }
        return depth;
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
            if (row is { Cancelled: true, DeletedUtc: null } && item.Cancelled)
            {
                // The date is deleted on both sides. What it was stays here for an undo.
                if (row.SyncState != SyncStates.Synced)
                {
                    row.ExternalEtag = null;
                    row.SyncState = SyncStates.Synced;
                    row.LastSyncedUtc = now;
                    if (await SyncQueues.Find(db, UserId, SyncQueues.Event, row.Id, ct) is { } entry)
                    {
                        db.SyncQueue.Remove(entry);
                    }
                }
                tally.Unchanged++;
                continue;
            }
            if (row != null && SyncRules.Unpushed(row.SyncState))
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
                        item.Cancelled ? null : PlanningJson.Write(item),
                        item.Cancelled ? "calendar_event_missing" : SyncQueues.BothSides,
                        now,
                        ct
                    );
                    tally.Notes.Add(ConflictNote(provider));
                }
                continue;
            }
            if (row != null && (row.DeletedUtc != null || !SyncRules.TakesRemote(row.SyncState)))
            {
                tally.Skipped++;
                continue;
            }
            if (row != null && row.ExternalEtag == item.Etag)
            {
                row.SyncState = SyncStates.Synced;
                if (linked || row.MeetingLink != null || RemoteRows.JoinLink(item) is not { } link)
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
            row ??= RemoteRows.NewEvent(UserId, provider.Id, item, ids[item.Id], calendar.Id, now);
            var whole = row.Description;
            var truncated = row.PushTruncated;
            var before = !isNew && row.SyncState == SyncStates.PendingPull ? EventStore.Snapshot(row) : null;
            if (!RemoteRows.Fill(row, item, series, master, calendar, now))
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
        var gone = existing.Count(pair =>
            !seen.Contains(pair.Key) && pair.Value is { DeletedUtc: null, ExternalEtag: not null }
        );
        if (gone > 0)
        {
            tally.Notes.Add(
                $"{gone} imported event(s) are no longer in {provider.Name}. They stay here until you delete them."
            );
        }
    }
}
