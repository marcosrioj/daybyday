using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Activity;

namespace DayByDay.Operations.Business.Backup.Archive;

internal static class SnapshotRules
{
    // Three wide scopes, and more mailboxes than one person connects.
    private const int MaxChoices = 50;

    public static void Validate(BackupSnapshot snapshot)
    {
        Require(Utc(snapshot.CreatedUtc));
        try
        {
            Activity(snapshot);
            Memory(snapshot);
            History(snapshot);
            Planning(snapshot);
            Settings(snapshot.Settings);
        }
        catch (Exception error) when (error is ApiErrorException or ArgumentException or JsonException)
        {
            throw BackupArchive.Invalid();
        }
    }

    private static void Activity(BackupSnapshot snapshot)
    {
        var ids = new HashSet<Guid>();
        var interactions = new HashSet<Guid>();
        foreach (var entry in snapshot.Activity)
        {
            Require(entry != null && entry.Id != Guid.Empty && ids.Add(entry.Id));
            // Mail marks tasks and events that mail sorting created, and sms what the owner did by text message.
            Require(entry.Source is "mcp" or "web" or "mail" or "sms");
            Require(Agent(entry.Agent, entry.Source));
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
                // Any action can carry changes. A list of the known ones refused the whole backup when it missed one.
                Require(entry.Status == "succeeded" && entry.Action != "activity_append");
                ActivityChanges.Decode(entry.ChangesJson);
            }
            if (entry.Action != "activity_append")
            {
                // A browser change is logged after it succeeds, with its comparison. An older creation has none.
                // MCP calls and mail sorting open an entry before the work.
                Require(entry.InteractionId == null);
                Require(
                    entry.Source is "mcp" or "mail"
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

    private static void Memory(BackupSnapshot snapshot)
    {
        var questions = new HashSet<Guid>();
        foreach (var row in snapshot.Questions)
        {
            Require(row != null && row.Id != Guid.Empty && questions.Add(row.Id));
            Require(row.Version > 0 && row.Source is "web" or "mcp");
            Require(Agent(row.Agent, row.Source));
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
        var ids = new HashSet<Guid>();
        foreach (var step in snapshot.QuestionVersions)
        {
            Require(
                step != null && step.Id != Guid.Empty && ids.Add(step.Id) && step.OperationId != Guid.Empty
            );
            Require(step.QuestionId != Guid.Empty && step.RecordVersion > 0);
            Require(Line(step.Operation, 32) && step.Operation.Length > 0);
            Require(step.Source is "web" or "mcp");
            Require(Agent(step.Agent, step.Source));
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
        var data = snapshot.Planning;
        var providers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in data.Accounts)
        {
            Require(row != null && Line(row.Provider, 16) && row.Provider.Length > 0);
            Require(Line(row.Account, 255) && providers.Add(row.Provider));
        }
        var lists = new HashSet<Guid>();
        foreach (var row in data.TaskLists)
        {
            Require(row != null && row.Id != Guid.Empty && lists.Add(row.Id));
            Require(Line(row.Title, 1024) && row.Version > 0 && SyncStates.Contains(row.SyncState));
            Require(
                Utc(row.CreatedUtc)
                    && Utc(row.UpdatedUtc)
                    && Optional(row.DeletedUtc)
                    && Optional(row.LastSyncedUtc)
            );
        }

        var calendars = new HashSet<Guid>();
        foreach (var row in data.Calendars)
        {
            Require(row != null && row.Id != Guid.Empty && calendars.Add(row.Id));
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
        }

        var tasks = new Dictionary<Guid, TaskEntry>();
        foreach (var row in data.Tasks)
        {
            Require(row != null && row.Id != Guid.Empty && tasks.TryAdd(row.Id, row));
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
            Require(row != null && row.Id != Guid.Empty && events.Add(row.Id));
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
            Require(row != null && row.Id != Guid.Empty && attachments.Add(row.Id));
            Require(row.OwnerKind is "task" or "event" or "question");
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
            Require(Agent(row.Agent, row.Source));
            Require(
                Json(row.BeforeJson, 2_000_000) && row.AfterJson != null && Json(row.AfterJson, 2_000_000)
            );
            Require(Utc(row.CreatedUtc) && Optional(row.UndoneUtc));
        }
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

    // Shape checks only. Each feature validates its settings when a restore applies them.
    private static void Settings(BackupSettings? settings)
    {
        if (settings == null)
        {
            return;
        }
        // A file has one of the two, by its age.
        Require(settings.Mail == null != (settings.Messages == null));
        if (settings.Mail is { } mail)
        {
            Require(Line(mail.TaskListId, 512) && (!mail.TriageEnabled || mail.TaskListId != null));
            Require(Line(mail.Zone, 100) && mail.Zone.Length > 0);
        }
        Require(settings.Messages is not { Length: > MaxChoices });
        foreach (var choice in settings.Messages ?? [])
        {
            Require(choice is { Channel: "" or "sms" or "email" });
            Require(choice.Provider == null == (choice.Address == null));
            Require(Line(choice.Provider, 16) && Line(choice.Address, 320));
            Require(choice.Creation is null or "off" or "review" or "automatic");
            Require(
                choice.UnlinkedKeepDays == null
                    || choice is { Channel: "", UnlinkedKeepDays: >= 1 and <= 1095 }
            );
            Require(Line(choice.TaskListId, 512) && Line(choice.Zone, 100));
        }
        Require(
            (settings.Messages ?? [])
                .Select(choice => (choice.Channel, choice.Provider, choice.Address))
                .Distinct()
                .Count() == (settings.Messages?.Length ?? 0)
        );
        if (settings.Assistants is { } assistants)
        {
            Require(Text(assistants.Rules, 600) && assistants.AskDays is >= 0 and <= 366);
        }
    }

    // Only an assistant's change carries a name.
    private static bool Agent(string? agent, string source) =>
        agent == null || source == "mcp" && Line(agent, 80);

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
