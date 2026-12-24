using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;

namespace DayByDay.Operations.Business.Backup.Archive;

// What an archive has to be before it replaces a user's records, and what its rows become.
internal static class RestoreRules
{
    // The archive that a user at the limit gives up for the safety copy: the oldest one that is not being restored.
    public static Guid? Oldest(BackupDto[] archives, Guid restoring) =>
        archives
            .Where(row => row.Id != restoring)
            .OrderBy(row => row.SavedUtc)
            .ThenBy(row => row.Id)
            .Select(row => (Guid?)row.Id)
            .FirstOrDefault();

    // A restore replaces what a user holds, so what the archive holds becomes what they keep. An archive that would take
    // them past a limit is refused before a safety copy is saved or anything is changed.
    public static void CheckLimits(BackupSnapshot snapshot, UserLimits limits)
    {
        if (limits.Questions > 0 && snapshot.Questions.Length > limits.Questions)
        {
            throw new ApiErrorException("question_limit", 409);
        }
        var data = snapshot.Planning;
        if (limits.Tasks > 0 && data.Tasks.Count(row => row.DeletedUtc == null) > limits.Tasks)
        {
            throw new ApiErrorException("task_limit", 409);
        }
        if (
            limits.Events > 0
            && data.Events.Count(row => row.DeletedUtc == null && row.SeriesId == null) > limits.Events
        )
        {
            throw new ApiErrorException("event_limit", 409);
        }
    }

    // The archive carries no user ID. Every restored row belongs to the user whose restore this is.
    public static void Assign(BackupSnapshot snapshot, Guid user)
    {
        foreach (var row in snapshot.Questions)
        {
            row.UserId = user;
        }
        foreach (var row in snapshot.Tags)
        {
            row.UserId = user;
        }
        foreach (var row in snapshot.QuestionVersions)
        {
            row.UserId = user;
        }
        foreach (var row in snapshot.Activity)
        {
            row.UserId = user;
        }
        var planning = snapshot.Planning;
        foreach (var row in planning.TaskLists)
        {
            row.UserId = user;
        }
        foreach (var row in planning.Calendars)
        {
            row.UserId = user;
        }
        foreach (var row in planning.Tasks)
        {
            row.UserId = user;
        }
        foreach (var row in planning.TaskItems)
        {
            row.UserId = user;
        }
        foreach (var row in planning.Events)
        {
            row.UserId = user;
        }
        foreach (var row in planning.Versions)
        {
            row.UserId = user;
        }
    }

    // An archive holds plain text. Its rows are encrypted with the key that the user has now, whatever key they had when the
    // archive was made. The text of the snapshot cannot be used after this.
    public static void Seal(BackupSnapshot snapshot, UserKey? key)
    {
        foreach (var row in snapshot.Questions)
        {
            key.Seal(row);
        }
        foreach (var row in snapshot.QuestionVersions)
        {
            key.Seal(row);
        }
        foreach (var row in snapshot.Activity)
        {
            key.Seal(row);
        }
    }

    // The sync queue, its positions and its watch channels are never archived, so a restore starts them again. Every
    // record that matched its provider now waits to be compared with it, because the stored etags may be stale. A record
    // with an edit that was never pushed keeps that edit and is compared by its etag on the next pull. A conflict
    // loses its stored remote copy, so it goes back to waiting to be pushed and is detected again.
    public static void Rebuild(PlanningBackup data)
    {
        // A task or an event is linked when it has an etag. Its external ID alone may only say where it came from. A
        // conflict without a copy at the provider was a refused creation, which is tried again.
        static string State(string? link, string state) =>
            (state, link) switch
            {
                ("conflict", null) => "local_only",
                ("conflict", _) => "pending_push",
                ("synced", not null) => "pending_pull",
                _ => state,
            };
        foreach (var row in data.TaskLists)
        {
            row.SyncState = State(row.ExternalId, row.SyncState);
        }
        foreach (var row in data.Calendars)
        {
            row.SyncState = State(row.ExternalId, row.SyncState);
        }
        foreach (var row in data.Tasks)
        {
            row.SyncState = State(row.ExternalEtag, row.SyncState);
        }
        foreach (var row in data.Events)
        {
            row.SyncState = State(row.ExternalEtag, row.SyncState);
        }
    }

    // A subtask is written after its parent and an exception after its series, whatever the batch size.
    public static IEnumerable<TaskEntry> Parents(TaskEntry[] tasks)
    {
        var byId = tasks.ToDictionary(row => row.Id);
        int Depth(TaskEntry row)
        {
            var depth = 0;
            for (
                var at = row;
                at.ParentId is { } parent && byId.TryGetValue(parent, out var next) && depth <= tasks.Length;
                at = next
            )
            {
                depth++;
            }
            return depth;
        }
        return tasks.OrderBy(Depth);
    }

    public static IEnumerable<EventEntry> Series(EventEntry[] events) =>
        events.Where(row => row.SeriesId == null).Concat(events.Where(row => row.SeriesId != null));
}
