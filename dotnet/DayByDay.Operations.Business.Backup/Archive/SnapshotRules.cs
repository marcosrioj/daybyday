using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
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
                        || entry.Action is "task_create" or "event_create" or "question_create"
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
