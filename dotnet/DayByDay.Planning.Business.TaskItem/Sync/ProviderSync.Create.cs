using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// Records that no provider has seen. A local list, task or event without a link is created at the provider by a run,
// through the same queue, backoff and conflict handling as an edit. Each one is created once: a record that the
// provider already holds is linked instead of created again, and a new event carries an ID of its own, so a retry
// after a lost answer finds it.
internal sealed partial class ProviderSync
{
    // A list delete that the user chose to send although the provider still holds tasks in the list.
    internal const string ForceDelete = "force_delete";

    // The provider still holds tasks in a list that was deleted here, so the list was not deleted there.
    internal const string ListNotEmpty = "remote_list_not_empty";

    // ---- link what the provider already holds ----

    // Runs before a pull. A local record with no link that matches a remote record no local record uses is linked to
    // it, so neither a restore of an older backup nor a lost answer creates a second copy. The remote copy then
    // replaces the local fields on the pull, and the local copy stays in the record history.
    private async Task Adopt(ImportData data, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lists = await db
            .TaskLists.Where(row =>
                row.UserId == userId
                && row.ExternalId == null
                && row.DeletedUtc == null
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        var heldLists = (
            await db
                .TaskLists.Where(row =>
                    row.UserId == userId && row.Provider == provider.Id && row.ExternalId != null
                )
                .Select(row => row.ExternalId!)
                .ToArrayAsync(ct)
        ).ToHashSet(StringComparer.Ordinal);
        var freeLists = data.Lists.Where(item => !heldLists.Contains(item.Id)).ToList();
        foreach (var row in lists)
        {
            var match = freeLists.FirstOrDefault(item =>
                string.Equals(item.Title, row.Title, StringComparison.OrdinalIgnoreCase)
            );
            if (match != null)
            {
                freeLists.Remove(match);
                row.Provider = provider.Id;
                row.ExternalId = match.Id;
                row.SyncState = SyncStates.PendingPull;
            }
        }
        await db.SaveChangesAsync(ct);

        var linkedLists = await db
            .TaskLists.Where(row =>
                row.UserId == userId && row.Provider == provider.Id && row.ExternalId != null
            )
            .ToDictionaryAsync(row => row.Id, row => row.ExternalId!, ct);
        var linkedTasks = await db
            .Tasks.Where(row =>
                row.UserId == userId && row.Provider == provider.Id && row.ExternalEtag != null
            )
            .Select(row => new { row.Id, ExternalId = row.ExternalId! })
            .ToArrayAsync(ct);
        var taken = linkedTasks.Select(row => row.ExternalId).ToHashSet(StringComparer.Ordinal);
        var externalOf = linkedTasks.ToDictionary(row => row.Id, row => row.ExternalId);
        var freeTasks = data.Tasks.Where(item => !item.ReadOnly && !taken.Contains(item.Id)).ToList();
        var tasks = await db
            .Tasks.Where(row =>
                row.UserId == userId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.ParentId != null)
            .ThenBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        foreach (var row in tasks)
        {
            // A task made from the provider's own copy already names it.
            var match =
                row.Provider == provider.Id
                    ? freeTasks.FirstOrDefault(item => item.Id == row.ExternalId)
                    : null;
            if (match == null)
            {
                string? parent = null;
                if (
                    !linkedLists.TryGetValue(row.ListId, out var list)
                    || (row.ParentId != null && !externalOf.TryGetValue(row.ParentId.Value, out parent))
                )
                {
                    continue;
                }
                match = freeTasks.FirstOrDefault(item =>
                    item.ListId == list
                    && item.ParentId == parent
                    && item.Title == row.Title
                    && item.DueDate == row.DueDate
                );
            }
            if (match != null)
            {
                freeTasks.Remove(match);
                row.Provider = provider.Id;
                row.ExternalId = match.Id;
                row.ExternalEtag = "";
                row.SyncState = SyncStates.PendingPull;
                externalOf[row.Id] = match.Id;
            }
        }

        var heldEvents = (
            await db
                .Events.Where(row =>
                    row.UserId == userId && row.Provider == provider.Id && row.ExternalEtag != null
                )
                .Select(row => row.ExternalId!)
                .ToArrayAsync(ct)
        ).ToHashSet(StringComparer.Ordinal);
        var freeEvents = data
            .Events.Where(item => !item.Cancelled && item.SeriesId == null && !heldEvents.Contains(item.Id))
            .ToList();
        var events = await db
            .Events.Where(row =>
                row.UserId == userId
                && row.ExternalEtag == null
                && row.SeriesId == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .ToArrayAsync(ct);
        foreach (var row in events)
        {
            // An event made from the provider's own copy already names it. A provider may also keep the ID this app sent,
            // so a lost answer is found by that ID.
            var match = freeEvents.FirstOrDefault(item =>
                item.Id == row.Id.ToString("N") || (row.Provider == provider.Id && item.Id == row.ExternalId)
            )
                ?? freeEvents.FirstOrDefault(item =>
                    item.Title == row.Title
                    && (
                        row.StartUtc != null
                            ? item.Start?.Utc == row.StartUtc && item.End?.Utc == row.EndUtc
                            : item.Start?.Date == row.StartDate && item.End?.Date == row.EndDate
                    )
                )
                // An email and the provider's own copy of an invitation or booking describe one event in other words,
                // and the email may give no end.
                ?? (
                    row.Source == WriteSource.Mail
                        ? freeEvents.FirstOrDefault(item =>
                            (
                                row.StartUtc != null
                                    ? item.Start?.Utc == row.StartUtc
                                    : item.Start?.Date == row.StartDate
                            )
                            && TitleMatch.Score(item.Title, row.Title) >= TitleMatch.Close
                        )
                        : null
                );
            if (match != null)
            {
                freeEvents.Remove(match);
                row.Provider = provider.Id;
                row.ExternalId = match.Id;
                row.ExternalEtag = "";
                row.SyncState = SyncStates.PendingPull;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- create ----

    // Settles a record that was just created. An edit made while the call ran keeps the record waiting to be pushed,
    // with the etag the provider just assigned.
    private async Task Linked(
        string kind,
        Guid id,
        int version,
        string externalId,
        string? etag,
        bool truncated,
        DateTimeOffset now,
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
        var entry = await SyncQueues.Find(db, userId, kind, id, ct);
        if (entry != null)
        {
            db.SyncQueue.Remove(entry);
        }
        await db.SaveChangesAsync(ct);
    }

    // The provider refused a new record. A refusal that will not change becomes a conflict with no remote copy, which
    // the user settles. Anything else waits with backoff and is never dropped.
    private async Task Refused(
        string kind,
        Guid id,
        ApiErrorException error,
        DateTimeOffset now,
        SyncTally tally,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await SyncQueues.Find(db, userId, kind, id, ct);
        if (Permanent.Contains(error.Message) || error.Status == 409)
        {
            if (kind == SyncQueues.List)
            {
                (
                    await db.TaskLists.FirstAsync(item => item.UserId == userId && item.Id == id, ct)
                ).SyncState = SyncStates.Conflict;
            }
            else if (kind == SyncQueues.Task)
            {
                (await db.Tasks.FirstAsync(item => item.UserId == userId && item.Id == id, ct)).SyncState =
                    SyncStates.Conflict;
            }
            else
            {
                (await db.Events.FirstAsync(item => item.UserId == userId && item.Id == id, ct)).SyncState =
                    SyncStates.Conflict;
            }
            await SyncQueues.Conflict(db, userId, provider.Id, kind, id, null, error.Message, now, ct);
            tally.Notes.Add(
                $"A new record could not be created in {provider.Name}. Nothing was changed there. Choose what to do with it."
            );
        }
        else
        {
            await Retry(db, kind, id, entry, error.Message, now, tally, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task CreateLists(SyncTally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .TaskLists.AsNoTracking()
            .Where(row =>
                row.UserId == userId
                && row.ExternalId == null
                && row.DeletedUtc == null
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.CreatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .TaskLists.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
            if (row is not { ExternalId: null, DeletedUtc: null } || !Creatable(row.SyncState))
            {
                continue;
            }
            var (_, due) = await Gate(db, SyncQueues.List, id, now, ct);
            if (!due)
            {
                continue;
            }
            string externalId;
            try
            {
                externalId = await provider.CreateList(row.Title, ct);
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Refused(SyncQueues.List, id, error, now, tally, ct);
                continue;
            }
            await Linked(SyncQueues.List, id, row.Version, externalId, null, false, now, ct);
            tally.Pushed++;
        }
    }

    private async Task CreateTasks(SyncTally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        // A task before its subtasks, so a subtask finds the external ID of its parent.
        var ids = await list
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == userId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.ParentId != null)
            .ThenBy(row => row.CreatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .Tasks.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
            if (row is not { ExternalEtag: null, DeletedUtc: null } || !Creatable(row.SyncState))
            {
                continue;
            }
            var (_, due) = await Gate(db, SyncQueues.Task, id, now, ct);
            if (!due)
            {
                continue;
            }
            // A task waits for its list, and a subtask for its parent, to exist at the provider.
            var listExternal = await db
                .TaskLists.Where(item => item.Id == row.ListId && item.Provider == provider.Id)
                .Select(item => item.ExternalId)
                .FirstOrDefaultAsync(ct);
            string? parentExternal = null;
            if (row.ParentId != null)
            {
                parentExternal = await db
                    .Tasks.Where(item =>
                        item.Id == row.ParentId && item.Provider == provider.Id && item.ExternalEtag != null
                    )
                    .Select(item => item.ExternalId)
                    .FirstOrDefaultAsync(ct);
            }
            if (listExternal == null || (row.ParentId != null && parentExternal == null))
            {
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            Created created;
            try
            {
                created = await provider.CreateTask(
                    new(
                        listExternal,
                        parentExternal,
                        row.Title,
                        text,
                        row.DueDate,
                        row.Deadline,
                        row.Completed
                    ),
                    ct
                );
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Refused(SyncQueues.Task, id, error, now, tally, ct);
                continue;
            }
            await Linked(
                SyncQueues.Task,
                id,
                row.Version,
                created.ExternalId,
                created.Etag,
                truncated,
                now,
                ct
            );
            tally.Pushed++;
            tally.Truncated += truncated ? 1 : 0;
        }
    }

    private async Task CreateEvents(SyncTally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        // A series before its exceptions, so an exception finds the external ID of its series.
        var ids = await list
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == userId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.SeriesId != null)
            .ThenBy(row => row.CreatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .Events.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
            if (row is not { ExternalEtag: null, DeletedUtc: null } || !Creatable(row.SyncState))
            {
                continue;
            }
            var (_, due) = await Gate(db, SyncQueues.Event, id, now, ct);
            if (!due)
            {
                continue;
            }
            if (row.SeriesId == null)
            {
                await CreateEvent(row, tally, now, ct);
                continue;
            }
            var series = await db
                .Events.Where(item =>
                    item.Id == row.SeriesId && item.Provider == provider.Id && item.ExternalEtag != null
                )
                .Select(item => item.ExternalId)
                .FirstOrDefaultAsync(ct);
            if (series != null)
            {
                await CreateException(row, series, tally, now, ct);
            }
        }
    }

    private async Task CreateEvent(EventEntry row, SyncTally tally, DateTimeOffset now, CancellationToken ct)
    {
        var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
        string? rule = null;
        if (row.RecurrenceRule != null)
        {
            rule = RecurrenceRule.TryParse(row.RecurrenceRule)?.ToRrule();
            if (rule == null)
            {
                await Refused(SyncQueues.Event, row.Id, new("invalid_calendar_event"), now, tally, ct);
                return;
            }
        }
        Created created;
        try
        {
            created = await provider.CreateEvent(new(Draft(row, text), rule), ct);
        }
        catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
        {
            await Refused(SyncQueues.Event, row.Id, error, now, tally, ct);
            return;
        }
        await Linked(
            SyncQueues.Event,
            row.Id,
            row.Version,
            created.ExternalId,
            created.Etag,
            truncated,
            now,
            ct
        );
        tally.Pushed++;
        tally.Truncated += truncated ? 1 : 0;
    }

    // An occurrence changed or cancelled here for a series the provider holds. The provider finds it by its original
    // start, and records the exception when the occurrence is edited or deleted.
    private async Task CreateException(
        EventEntry row,
        string series,
        SyncTally tally,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
        RemoteEvent? held;
        string etag;
        try
        {
            held = await provider.ReadOccurrence(series, row.OriginalStartUtc, row.OriginalStartDate, ct);
            if (held == null)
            {
                await Refused(SyncQueues.Event, row.Id, new("calendar_event_missing", 404), now, tally, ct);
                return;
            }
            etag = held.Etag;
            if (row.Cancelled)
            {
                await provider.DeleteEvent(held.Id, etag, ct);
            }
            else
            {
                etag = await provider.PushEvent(new(held.Id, Update(row, text, held.Id, etag)), ct);
            }
        }
        catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
        {
            await Refused(SyncQueues.Event, row.Id, error, now, tally, ct);
            return;
        }
        await Linked(SyncQueues.Event, row.Id, row.Version, held.Id, etag, truncated, now, ct);
        tally.Pushed++;
        tally.Truncated += truncated ? 1 : 0;
    }

    private static bool Creatable(string state) => state is SyncStates.LocalOnly or SyncStates.PendingPush;

    private static CalendarCreateRequestDto Draft(EventEntry row, string text) =>
        new(
            row.Id.ToString("N"),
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
            PlanningJson.EventReminders(row.RemindersJson)
        );

    // A series master writes its repeat rule with its fields. The rule is parsed and written again, never sent as
    // stored. A rule this app cannot parse leaves the remote rule as it is, and an occurrence never carries a rule.
    private static RepeatChange? Repeat(EventEntry row)
    {
        if (row.SeriesId != null)
        {
            return null;
        }
        if (row.RecurrenceRule == null)
        {
            return new(null);
        }
        return RecurrenceRule.TryParse(row.RecurrenceRule) is { } rule ? new(rule.ToRrule()) : null;
    }

    // ---- delete lists ----

    // A list deleted here is deleted at the provider only after its tasks were pushed, and only when the provider holds
    // no task in it that this app did not delete. Deleting a list there can delete its tasks, so a task added or kept
    // there is never lost silently: the list becomes a conflict, and the user chooses.
    private async Task DeleteLists(SyncTally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .TaskLists.AsNoTracking()
            .Where(row =>
                row.UserId == userId
                && row.Provider == provider.Id
                && row.ExternalId != null
                && row.DeletedUtc != null
                && row.SyncState == SyncStates.PendingPush
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db.TaskLists.FirstOrDefaultAsync(
                item => item.UserId == userId && item.Id == id,
                ct
            );
            if (row is not { DeletedUtc: not null, ExternalId: not null, SyncState: SyncStates.PendingPush })
            {
                continue;
            }
            var (entry, due) = await Gate(db, SyncQueues.List, id, now, ct);
            if (!due)
            {
                continue;
            }
            // Its tasks are deleted first. One that still waits for its own push holds the list back.
            if (
                await db.Tasks.AnyAsync(
                    item =>
                        item.UserId == userId
                        && item.ListId == id
                        && item.ExternalEtag != null
                        && (
                            item.SyncState == SyncStates.PendingPush || item.SyncState == SyncStates.Conflict
                        ),
                    ct
                )
            )
            {
                continue;
            }
            var forced = entry?.LastError == ForceDelete;
            try
            {
                var left = await provider.CountListTasks(row.ExternalId!, ct);
                if (left > 0 && !forced)
                {
                    row.SyncState = SyncStates.Conflict;
                    await SyncQueues.Conflict(
                        db,
                        userId,
                        provider.Id,
                        SyncQueues.List,
                        id,
                        JsonSerializer.Serialize(
                            new { title = row.Title, tasks = left },
                            PlanningJson.Options
                        ),
                        ListNotEmpty,
                        now,
                        ct
                    );
                    tally.Notes.Add(
                        $"A list deleted here still holds tasks in {provider.Name}, so it was not deleted there. Choose what to do with it."
                    );
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                await provider.DeleteList(row.ExternalId!, ct);
            }
            catch (ApiErrorException error) when (error.Message == "task_missing")
            {
                // The provider no longer has the list, which is what the delete wanted.
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Refused(SyncQueues.List, id, error, now, tally, ct);
                continue;
            }
            await using var settle = await factory.CreateDbContextAsync(ct);
            var done = await settle.TaskLists.FirstAsync(item => item.UserId == userId && item.Id == id, ct);
            done.SyncState = SyncStates.Synced;
            done.LastSyncedUtc = now;
            var queued = await SyncQueues.Find(settle, userId, SyncQueues.List, id, ct);
            if (queued != null)
            {
                settle.SyncQueue.Remove(queued);
            }
            await settle.SaveChangesAsync(ct);
            tally.Pushed++;
        }
    }
}
