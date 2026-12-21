using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Activity;

namespace DayByDay.Operations.Business.Backup.Archive;

internal static class SnapshotRules
{
    public static void Validate(BackupSnapshot snapshot)
    {
        Require(Utc(snapshot.CreatedUtc));
        try
        {
            Activity(snapshot);
            Knowledge(snapshot);
            History(snapshot);
            Planning(snapshot);
            Settings(snapshot.Settings);
        }
        catch (Exception error) when (error is ApiErrorException or ArgumentException or JsonException)
        {
            throw BackupArchive.Invalid();
        }
    }

    // Actions whose successful entries can carry a comparison of changed fields.
    private static readonly string[] Changed =
    [
        "task_update",
        "task_delete",
        "task_completion",
        "task_complete_day",
        "event_update",
        "event_delete",
        "event_completion",
        "question_update",
        "question_delete",
        "tag_update",
        "tag_delete",
        "mail_send",
        "mail_reply",
        "mail_forward",
        "mail_draft_send",
        "mail_draft_create",
        "mail_draft_update",
        "mail_draft_delete",
        "mail_label_create",
        "mail_label_update",
        "mail_label_delete",
        "mail_modify",
        "mail_trash",
        // Historical comparisons can still be present in the activity log.
        "routine_update",
        "run_cancel",
    ];

    private static void Activity(BackupSnapshot snapshot)
    {
        var ids = new HashSet<Guid>();
        var interactions = new HashSet<Guid>();
        foreach (var entry in snapshot.Activity)
        {
            Require(entry != null && entry.Id != Guid.Empty && ids.Add(entry.Id));
            // Gmail marks tasks and events that mail sorting created.
            Require(entry.Source is "mcp" or "api" or "web" or "gmail");
            Require(Text(entry.Action, 64) && entry.Action.Length > 0);
            Require(entry.Action.All(c => char.IsAsciiLetterLower(c) || c == '_'));
            Require(entry.Status is "started" or "succeeded" or "failed" or "cancelled");
            Require(Utc(entry.StartedUtc));
            Require(
                entry.FinishedUtc is { } finish
                    ? Utc(finish) && entry.Status != "started"
                    : entry.Status == "started"
            );
            Require(Text(entry.Target, 2048) && Text(entry.Detail, 2000) && Text(entry.Outcome, 256));
            if (entry.ChangesJson != null)
            {
                Require(entry.Status == "succeeded");
                Require(Changed.Contains(entry.Action));
                ActivityChanges.Decode(entry.ChangesJson);
            }
            if (entry.Action != "activity_append")
            {
                // A browser or API change is logged after it succeeds, with its comparison. A creation links
                // the new record without one. MCP calls and mail sorting open an entry before the work.
                Require(entry.InteractionId == null);
                Require(
                    entry.Source is "mcp" or "gmail"
                        || entry.ChangesJson != null
                        || entry.Action
                            is "task_create"
                                or "event_create"
                                or "question_create"
                                or "task_list_create"
                );
                interactions.Add(entry.Id);
            }
            else if (entry.Source != "mcp" || entry.Status == "succeeded")
            {
                Require(entry.InteractionId != null && !string.IsNullOrWhiteSpace(entry.Detail));
            }
        }

        foreach (var entry in snapshot.Activity)
        {
            // A failed MCP append can be logged before a parent was found.
            Require(entry.InteractionId == null || interactions.Contains(entry.InteractionId.Value));
        }
    }

    private static void Knowledge(BackupSnapshot snapshot)
    {
        var questions = new HashSet<Guid>();
        foreach (var row in snapshot.Questions)
        {
            Require(row != null && row.Id != Guid.Empty && questions.Add(row.Id));
            Require(row.Version > 0 && row.Source is "api" or "web" or "mcp");
            Require(Utc(row.CreatedUtc) && Utc(row.UpdatedUtc));
            Require(Text(row.Question, 500) && !string.IsNullOrWhiteSpace(row.Question));
            Require(row.Answer == null || (Text(row.Answer, 8000) && !string.IsNullOrWhiteSpace(row.Answer)));
        }

        var tags = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tag in snapshot.Tags)
        {
            Require(tag != null && tag.Id != Guid.Empty && tags.Add(tag.Id));
            Require(Text(tag.Name, 48) && tag.Name.Length > 0 && names.Add(tag.Name));
            Require(tag.Name == tag.Name.Trim().Normalize().ToLowerInvariant());
            foreach (var rune in tag.Name.EnumerateRunes())
            {
                Require(Rune.IsLetterOrDigit(rune) || rune.Value is ' ' or '.' or '_' or '-');
            }
        }

        var referencedTags = new HashSet<Guid>();
        Require(snapshot.QuestionTags.All(link => link != null));
        foreach (var group in snapshot.QuestionTags.GroupBy(link => link.QuestionId))
        {
            Require(questions.Contains(group.Key) && group.Count() <= 12);
            var assigned = new HashSet<Guid>();
            int position = 0;
            foreach (var link in group.OrderBy(link => link.Position))
            {
                Require(link.Position == position++ && tags.Contains(link.TagId) && assigned.Add(link.TagId));
                referencedTags.Add(link.TagId);
            }
        }
        Require(referencedTags.Count == tags.Count);
    }

    private static void History(BackupSnapshot snapshot)
    {
        if (snapshot.QuestionVersions is not { } steps)
        {
            return;
        }
        var ids = new HashSet<Guid>();
        foreach (var step in steps)
        {
            Require(
                step != null && step.Id != Guid.Empty && ids.Add(step.Id) && step.OperationId != Guid.Empty
            );
            Require(step.QuestionId != Guid.Empty && step.RecordVersion > 0);
            Require(Line(step.Operation, 32) && step.Operation.Length > 0);
            Require(step.Source is "api" or "web" or "mcp");
            Require(Utc(step.CreatedUtc) && (step.UndoneUtc == null || Utc(step.UndoneUtc.Value)));
            Require(Json(step.BeforeJson, 2_000_000) && Json(step.AfterJson, 2_000_000));
        }
    }

    private static readonly string[] SyncStates =
    [
        "synced",
        "pending_push",
        "pending_pull",
        "conflict",
        "local_only",
    ];

    // Planning rows are checked for the references a restore needs and for values the database would refuse.
    private static void Planning(BackupSnapshot snapshot)
    {
        if (snapshot.Planning is not { } data)
        {
            return;
        }
        Require(
            data.TaskLists != null
                && data.Calendars != null
                && data.Tasks != null
                && data.TaskItems != null
                && data.Events != null
                && data.Attachments != null
                && data.Versions != null
        );
        var users = new HashSet<Guid>();
        var lists = new HashSet<Guid>();
        foreach (var row in data.TaskLists)
        {
            Require(row != null && row.Id != Guid.Empty && lists.Add(row.Id) && row.UserId != Guid.Empty);
            Require(Line(row.Title, 1024) && row.Version > 0 && SyncStates.Contains(row.SyncState));
            Require(
                Utc(row.CreatedUtc)
                    && Utc(row.UpdatedUtc)
                    && Optional(row.DeletedUtc)
                    && Optional(row.LastSyncedUtc)
            );
            users.Add(row.UserId);
        }

        var calendars = new HashSet<Guid>();
        foreach (var row in data.Calendars)
        {
            Require(row != null && row.Id != Guid.Empty && calendars.Add(row.Id) && row.UserId != Guid.Empty);
            Require(
                Line(row.Title, 1024)
                    && Line(row.Zone, 100)
                    && row.Version > 0
                    && SyncStates.Contains(row.SyncState)
            );
            Require(
                Utc(row.CreatedUtc)
                    && Utc(row.UpdatedUtc)
                    && Optional(row.DeletedUtc)
                    && Optional(row.LastSyncedUtc)
            );
            users.Add(row.UserId);
        }

        var tasks = new Dictionary<Guid, TaskEntry>();
        foreach (var row in data.Tasks)
        {
            Require(
                row != null && row.Id != Guid.Empty && tasks.TryAdd(row.Id, row) && row.UserId != Guid.Empty
            );
            Require(lists.Contains(row.ListId) && row.ParentId != row.Id);
            Require(Text(row.Title, 1024) && Text(row.Description, 200_000) && Text(row.Source, 8));
            Require(row.Version > 0 && row.Priority is >= 0 and <= 3 && SyncStates.Contains(row.SyncState));
            Require(Json(row.RemindersJson, 100_000) && Json(row.LinksJson, 100_000));
            Require(
                Utc(row.CreatedUtc)
                    && Utc(row.UpdatedUtc)
                    && Optional(row.DeletedUtc)
                    && Optional(row.CompletedUtc)
                    && Optional(row.LastSyncedUtc)
            );
        }
        foreach (var row in data.Tasks.Where(row => row.ParentId != null))
        {
            Require(tasks.ContainsKey(row.ParentId!.Value));
        }

        var items = new HashSet<Guid>();
        foreach (var row in data.TaskItems)
        {
            Require(
                row != null && row.Id != Guid.Empty && items.Add(row.Id) && tasks.ContainsKey(row.TaskId)
            );
            Require(Text(row.Text, 2000) && row.Version > 0);
            Require(Utc(row.CreatedUtc) && Utc(row.UpdatedUtc) && Optional(row.CheckedUtc));
        }

        var events = new HashSet<Guid>();
        foreach (var row in data.Events)
        {
            Require(row != null && row.Id != Guid.Empty && events.Add(row.Id) && row.UserId != Guid.Empty);
            Require(calendars.Contains(row.CalendarId) && row.SeriesId != row.Id);
            Require(
                Text(row.Title, 1024)
                    && Text(row.Description, 200_000)
                    && Text(row.Location, 2048)
                    && Text(row.Source, 8)
            );
            Require(row.Version > 0 && SyncStates.Contains(row.SyncState));
            Require(Json(row.RemindersJson, 100_000) && Json(row.AttendeesJson, 500_000));
            Require(
                Utc(row.CreatedUtc)
                    && Utc(row.UpdatedUtc)
                    && Optional(row.DeletedUtc)
                    && Optional(row.StartUtc)
                    && Optional(row.EndUtc)
                    && Optional(row.OriginalStartUtc)
                    && Optional(row.LastSyncedUtc)
            );
        }
        foreach (var row in data.Events.Where(row => row.SeriesId != null))
        {
            Require(events.Contains(row.SeriesId!.Value));
        }

        var attachments = new HashSet<Guid>();
        foreach (var row in data.Attachments)
        {
            Require(row != null && row.Id != Guid.Empty && attachments.Add(row.Id) && row.Content != null);
            Require(row.OwnerKind is "task" or "event" or "question" && row.SizeBytes == row.Content.Length);
            Require(Line(row.FileName, 255) && row.FileName.Length > 0 && Line(row.ContentType, 255));
            Require(
                Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(row.Content))
                    == row.Sha256
            );
            Require(Utc(row.CreatedUtc));
        }

        var steps = new HashSet<Guid>();
        foreach (var row in data.Versions)
        {
            Require(row != null && row.Id != Guid.Empty && steps.Add(row.Id) && row.RecordId != Guid.Empty);
            Require(row.Kind is "task" or "event" && row.RecordVersion > 0 && row.OperationId != Guid.Empty);
            Require(Text(row.Operation, 32) && Text(row.Source, 8));
            Require(
                Json(row.BeforeJson, 2_000_000) && row.AfterJson != null && Json(row.AfterJson, 2_000_000)
            );
            Require(Utc(row.CreatedUtc) && Optional(row.UndoneUtc));
        }
        Require(users.Count <= 1);
    }

    private static bool Optional(DateTimeOffset? instant) => instant == null || Utc(instant.Value);

    private static bool Json(string? value, int limit)
    {
        if (value == null)
        {
            return true;
        }
        if (value.Length > limit)
        {
            return false;
        }
        try
        {
            using var document = JsonDocument.Parse(value);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // Shape checks only. Mail and Assistant validate changes offline when applying a restore.
    private static void Settings(BackupSettings? settings)
    {
        if (settings == null)
        {
            return;
        }
        var mail = settings.Mail;
        Require(mail != null);
        // Mail accepts a 30-character project and a 255-character resource plus the path segments.
        Require(Line(mail.Topic, 302) && Line(mail.Subscription, 309) && Line(mail.ServiceAccount, 300));
        Require(Line(mail.TaskListId, 512) && (!mail.TriageEnabled || mail.TaskListId != null));
        Require(Line(mail.Zone, 100) && mail.Zone.Length > 0);
        var ai = settings.OpenAi;
        Require(ai != null && ai.Provider is "chatgpt" or "platform");
        Require(Line(ai.ChatGptModel, 128) && Line(ai.ChatGptEffort, 32));
        Require(Line(ai.PlatformModel, 128) && Line(ai.PlatformEffort, 32));
        Require(ai.ChatGptModel != null || ai.ChatGptEffort == null);
        Require(ai.PlatformModel != null || ai.PlatformEffort == null);
    }

    private static bool Line(string? value, int limit) =>
        value == null || value.Length > 0 && value.Length <= limit && !value.Any(char.IsControl);

    private static bool Text(string value, int limit) => value.Length <= limit && !value.Contains('\0');

    private static bool Utc(DateTimeOffset instant) =>
        instant.Offset == TimeSpan.Zero
        && instant != DateTimeOffset.MinValue
        && instant != DateTimeOffset.MaxValue;

    private static void Require([DoesNotReturnIf(false)] bool valid)
    {
        if (!valid)
        {
            throw BackupArchive.Invalid();
        }
    }
}
