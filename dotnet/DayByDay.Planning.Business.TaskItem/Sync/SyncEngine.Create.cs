using System.Globalization;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// Records that Google has never seen. A local list, task or event with no Google link is created at Google by a run,
// through the same queue, backoff and conflict handling as an edit. Each one is created once: a record that Google
// already holds is linked instead of created again, and a new event carries the ID Google keeps, so a retry after a lost
// answer finds it.
internal sealed partial class SyncEngine
{
    // A list delete that the owner chose to send although Google still holds tasks in the list.
    internal const string ForceDelete = "force_delete";

    // Google still holds tasks in a list that was deleted here, so the list was not deleted there.
    internal const string ListNotEmpty = "google_list_not_empty";

    // ---- link what Google already holds ----

    // Runs before a pull. A local record with no link that matches a record Google holds and no local record uses is
    // linked to it, so neither a restore of an older backup nor a lost answer creates a second copy. Google's copy
    // then replaces the local fields on the pull, and the local copy stays in the record history.
    private async Task Adopt(ImportData data, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lists = await db
            .TaskLists.Where(row =>
                row.UserId == UserId
                && row.GoogleId == null
                && row.DeletedUtc == null
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        var heldLists = (
            await db
                .TaskLists.Where(row => row.UserId == UserId && row.GoogleId != null)
                .Select(row => row.GoogleId!)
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
                row.GoogleId = match.Id;
                row.SyncState = SyncStates.PendingPull;
            }
        }
        await db.SaveChangesAsync(ct);

        var googleLists = await db
            .TaskLists.Where(row => row.UserId == UserId && row.GoogleId != null)
            .ToDictionaryAsync(row => row.Id, row => row.GoogleId!, ct);
        var googleTasks = await db
            .Tasks.Where(row => row.UserId == UserId && row.GoogleId != null)
            .Select(row => new { row.Id, GoogleId = row.GoogleId! })
            .ToArrayAsync(ct);
        var taken = googleTasks.Select(row => row.GoogleId).ToHashSet(StringComparer.Ordinal);
        var googleOf = googleTasks.ToDictionary(row => row.Id, row => row.GoogleId);
        var freeTasks = data.Tasks.Where(item => !item.ReadOnly && !taken.Contains(item.Id)).ToList();
        var tasks = await db
            .Tasks.Where(row =>
                row.UserId == UserId
                && row.GoogleId == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.ParentId != null)
            .ThenBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        foreach (var row in tasks)
        {
            string? parent = null;
            if (
                !googleLists.TryGetValue(row.ListId, out var list)
                || (row.ParentId != null && !googleOf.TryGetValue(row.ParentId.Value, out parent))
            )
            {
                continue;
            }
            var match = freeTasks.FirstOrDefault(item =>
                item.ListId == list
                && item.ParentId == parent
                && item.Title == row.Title
                && item.DueDate == row.DueDate
            );
            if (match != null)
            {
                freeTasks.Remove(match);
                row.GoogleId = match.Id;
                row.GoogleEtag = "";
                row.SyncState = SyncStates.PendingPull;
                googleOf[row.Id] = match.Id;
            }
        }

        var heldEvents = (
            await db
                .Events.Where(row => row.UserId == UserId && row.GoogleId != null)
                .Select(row => row.GoogleId!)
                .ToArrayAsync(ct)
        ).ToHashSet(StringComparer.Ordinal);
        var freeEvents = data
            .Events.Where(item =>
                item.Status != "cancelled" && item.RecurringEventId == null && !heldEvents.Contains(item.Id)
            )
            .ToList();
        var events = await db
            .Events.Where(row =>
                row.UserId == UserId
                && row.GoogleId == null
                && row.SeriesId == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .ToArrayAsync(ct);
        foreach (var row in events)
        {
            // A local event keeps the ID that Google keeps, so a lost answer is found by that ID first.
            var match = freeEvents.FirstOrDefault(item => item.Id == row.Id.ToString("N"))
                ?? freeEvents.FirstOrDefault(item =>
                    item.Summary == row.Title
                    && (
                        row.StartUtc != null
                            ? item.Start?.DateTime == row.StartUtc && item.End?.DateTime == row.EndUtc
                            : item.Start?.Date == row.StartDate && item.End?.Date == row.EndDate
                    )
                );
            if (match != null)
            {
                freeEvents.Remove(match);
                row.GoogleId = match.Id;
                row.GoogleEtag = "";
                row.SyncState = SyncStates.PendingPull;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- create ----

    // Settles a record that was just created at Google. An edit made while the call ran keeps the record waiting to be
    // pushed, with the etag Google just assigned.
    private async Task Linked(
        string kind,
        Guid id,
        int version,
        string googleId,
        string? etag,
        bool truncated,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (kind == SyncQueues.List)
        {
            var row = await db.TaskLists.FirstAsync(item => item.UserId == UserId && item.Id == id, ct);
            row.GoogleId = googleId;
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.LastSyncedUtc = now;
        }
        else if (kind == SyncQueues.Task)
        {
            var row = await db.Tasks.FirstAsync(item => item.UserId == UserId && item.Id == id, ct);
            row.GoogleId = googleId;
            row.GoogleEtag = etag;
            row.PushTruncated = truncated;
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.LastSyncedUtc = now;
        }
        else
        {
            var row = await db.Events.FirstAsync(item => item.UserId == UserId && item.Id == id, ct);
            row.GoogleId = googleId;
            row.GoogleEtag = etag;
            row.PushTruncated = truncated;
            row.SyncState = row.Version == version ? SyncStates.Synced : SyncStates.PendingPush;
            row.LastSyncedUtc = now;
        }
        var entry = await SyncQueues.Find(db, UserId, kind, id, ct);
        if (entry != null)
        {
            db.SyncQueue.Remove(entry);
        }
        await db.SaveChangesAsync(ct);
    }

    // Google refused a new record. A refusal that will not change becomes a conflict with no Google copy, which the
    // owner settles. Anything else waits with backoff and is never dropped.
    private async Task Refused(
        string kind,
        Guid id,
        ApiErrorException error,
        DateTimeOffset now,
        Tally tally,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await SyncQueues.Find(db, UserId, kind, id, ct);
        if (Permanent.Contains(error.Message) || error.Status == 409)
        {
            if (kind == SyncQueues.List)
            {
                (
                    await db.TaskLists.FirstAsync(item => item.UserId == UserId && item.Id == id, ct)
                ).SyncState = SyncStates.Conflict;
            }
            else if (kind == SyncQueues.Task)
            {
                (await db.Tasks.FirstAsync(item => item.UserId == UserId && item.Id == id, ct)).SyncState =
                    SyncStates.Conflict;
            }
            else
            {
                (await db.Events.FirstAsync(item => item.UserId == UserId && item.Id == id, ct)).SyncState =
                    SyncStates.Conflict;
            }
            await SyncQueues.Conflict(db, UserId, kind, id, null, error.Message, now, ct);
            tally.Notes.Add(
                "A new record could not be created in Google. Nothing was changed there. Choose what to do with it."
            );
        }
        else
        {
            await Retry(db, kind, id, entry, error.Message, now, tally, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task CreateLists(Tally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .TaskLists.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.GoogleId == null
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
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { GoogleId: null, DeletedUtc: null } || !Creatable(row.SyncState))
            {
                continue;
            }
            var (_, due) = await Gate(db, SyncQueues.List, id, now, ct);
            if (!due)
            {
                continue;
            }
            string googleId;
            try
            {
                googleId = await google.CreateList(row.Title, ct);
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Refused(SyncQueues.List, id, error, now, tally, ct);
                continue;
            }
            await Linked(SyncQueues.List, id, row.Version, googleId, null, false, now, ct);
            tally.Pushed++;
        }
    }

    private async Task CreateTasks(Tally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        // A task before its subtasks, so a subtask finds the Google ID of its parent.
        var ids = await list
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.GoogleId == null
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
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { GoogleId: null, DeletedUtc: null } || !Creatable(row.SyncState))
            {
                continue;
            }
            var (_, due) = await Gate(db, SyncQueues.Task, id, now, ct);
            if (!due)
            {
                continue;
            }
            // A task waits for its list, and a subtask for its parent, to exist at Google.
            var listGoogle = await db
                .TaskLists.Where(item => item.Id == row.ListId)
                .Select(item => item.GoogleId)
                .FirstOrDefaultAsync(ct);
            string? parentGoogle = null;
            if (row.ParentId != null)
            {
                parentGoogle = await db
                    .Tasks.Where(item => item.Id == row.ParentId)
                    .Select(item => item.GoogleId)
                    .FirstOrDefaultAsync(ct);
            }
            if (listGoogle == null || (row.ParentId != null && parentGoogle == null))
            {
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, out var truncated);
            Created created;
            try
            {
                created = await google.CreateTask(
                    new(listGoogle, parentGoogle, row.Title, text, row.DueDate, row.Deadline, row.Completed),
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
                created.GoogleId,
                created.Etag,
                truncated,
                now,
                ct
            );
            tally.Pushed++;
            tally.Truncated += truncated ? 1 : 0;
        }
    }

    private async Task CreateEvents(Tally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        // A series before its exceptions, so an exception finds the Google ID of its series.
        var ids = await list
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.GoogleId == null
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
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { GoogleId: null, DeletedUtc: null } || !Creatable(row.SyncState))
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
                .Events.Where(item => item.Id == row.SeriesId)
                .Select(item => item.GoogleId)
                .FirstOrDefaultAsync(ct);
            if (series != null)
            {
                await CreateException(row, series, tally, now, ct);
            }
        }
    }

    private async Task CreateEvent(EventEntry row, Tally tally, DateTimeOffset now, CancellationToken ct)
    {
        var text = SyncQueues.Shorten(row.Description, out var truncated);
        var googleId = row.Id.ToString("N");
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
        string etag;
        try
        {
            etag = await google.CreateEvent(new(Draft(row, googleId, text), rule), ct);
        }
        catch (ApiErrorException error) when (error.Status == 409 && !Disconnected.Contains(error.Message))
        {
            // The ID exists, so an earlier create reached Google and its answer was lost. The event is linked, and
            // an edit made since waits to be pushed.
            string? held;
            try
            {
                held = await google.ReadEvent(googleId, ct);
            }
            catch (ApiErrorException failure) when (!Disconnected.Contains(failure.Message))
            {
                await Refused(SyncQueues.Event, row.Id, failure, now, tally, ct);
                return;
            }
            if (EtagOf(held) is not { } found)
            {
                await Refused(SyncQueues.Event, row.Id, error, now, tally, ct);
                return;
            }
            await Linked(SyncQueues.Event, row.Id, row.Version, googleId, found, truncated, now, ct);
            tally.Pushed++;
            return;
        }
        catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
        {
            await Refused(SyncQueues.Event, row.Id, error, now, tally, ct);
            return;
        }
        await Linked(SyncQueues.Event, row.Id, row.Version, googleId, etag, truncated, now, ct);
        tally.Pushed++;
        tally.Truncated += truncated ? 1 : 0;
    }

    // An occurrence changed or cancelled here for a series that Google holds. Google names an occurrence by its
    // series and its original start, and creates the exception when the occurrence is edited or deleted.
    private async Task CreateException(
        EventEntry row,
        string series,
        Tally tally,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var instance = Instance(series, row);
        if (instance == null)
        {
            await Refused(SyncQueues.Event, row.Id, new("invalid_calendar_event"), now, tally, ct);
            return;
        }
        var text = SyncQueues.Shorten(row.Description, out var truncated);
        string? etag;
        try
        {
            etag = EtagOf(await google.ReadEvent(instance, ct));
            if (etag == null)
            {
                await Refused(SyncQueues.Event, row.Id, new("calendar_event_missing", 404), now, tally, ct);
                return;
            }
            if (row.Cancelled)
            {
                await google.DeleteEvent(instance, etag, ct);
            }
            else
            {
                etag = await google.PushEvent(new(instance, Update(row, text, instance, etag)), ct);
            }
        }
        catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
        {
            await Refused(SyncQueues.Event, row.Id, error, now, tally, ct);
            return;
        }
        await Linked(SyncQueues.Event, row.Id, row.Version, instance, etag, truncated, now, ct);
        tally.Pushed++;
        tally.Truncated += truncated ? 1 : 0;
    }

    // The ID Google gives one occurrence: the series ID, an underscore and the original start in UTC, or its date.
    internal static string? Instance(string series, EventEntry row) =>
        row.OriginalStartUtc is { } instant
            ? series
                + "_"
                + instant.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)
        : row.OriginalStartDate is { } day
            ? series + "_" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
        : null;

    private static string? EtagOf(string? json)
    {
        if (json == null)
        {
            return null;
        }
        using var document = JsonDocument.Parse(json);
        return
            document.RootElement.TryGetProperty("etag", out var tag) && tag.ValueKind == JsonValueKind.String
            ? tag.GetString()
            : null;
    }

    private static bool Creatable(string state) => state is SyncStates.LocalOnly or SyncStates.PendingPush;

    private static CalendarCreateRequestDto Draft(EventEntry row, string googleId, string text) =>
        new(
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
            PlanningJson.EventReminders(row.RemindersJson)
        );

    // A series master writes its repeat rule with its fields. The rule is parsed and written again, never sent as
    // stored. A rule this app cannot parse leaves Google's rule as it is, and an occurrence never carries a rule.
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

    // A list deleted here is deleted at Google only after its tasks were pushed, and only when Google holds no task in
    // it that this app did not delete. Google deletes every task of a deleted list, so a task added or kept at Google
    // since is never lost silently: the list becomes a conflict, and the owner chooses.
    private async Task DeleteLists(Tally tally, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .TaskLists.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.GoogleId != null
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
                item => item.UserId == UserId && item.Id == id,
                ct
            );
            if (row is not { DeletedUtc: not null, GoogleId: not null, SyncState: SyncStates.PendingPush })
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
                        item.UserId == UserId
                        && item.ListId == id
                        && item.GoogleId != null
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
                var left = await google.CountListTasks(row.GoogleId!, ct);
                if (left > 0 && !forced)
                {
                    row.SyncState = SyncStates.Conflict;
                    await SyncQueues.Conflict(
                        db,
                        UserId,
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
                        "A list deleted here still holds tasks in Google, so it was not deleted there. Choose what to do with it."
                    );
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                await google.DeleteList(row.GoogleId!, ct);
            }
            catch (ApiErrorException error) when (error.Message == "google_task_missing")
            {
                // Google no longer has the list, which is what the delete wanted.
            }
            catch (ApiErrorException error) when (!Disconnected.Contains(error.Message))
            {
                await Refused(SyncQueues.List, id, error, now, tally, ct);
                continue;
            }
            await using var settle = await factory.CreateDbContextAsync(ct);
            var done = await settle.TaskLists.FirstAsync(item => item.UserId == UserId && item.Id == id, ct);
            done.SyncState = SyncStates.Synced;
            done.LastSyncedUtc = now;
            var queued = await SyncQueues.Find(settle, UserId, SyncQueues.List, id, ct);
            if (queued != null)
            {
                settle.SyncQueue.Remove(queued);
            }
            await settle.SaveChangesAsync(ct);
            tally.Pushed++;
        }
    }
}
