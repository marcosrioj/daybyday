using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Activity;

namespace DayByDay.Operations.Business.Backup.Archive;

internal static class SnapshotRules
{
    private sealed record RunTicket(
        Guid RoutineId,
        int Version,
        string Kind,
        string Zone,
        [property: JsonPropertyName("At")] DateTimeOffset AtUtc,
        bool Simulate,
        bool Late
    );

    public static void Validate(BackupSnapshot snapshot)
    {
        Require(Utc(snapshot.CreatedUtc));
        try
        {
            Automation(snapshot);
            Activity(snapshot);
            Knowledge(snapshot);
        }
        catch (Exception error)
            when (error is ApiErrorException or ArgumentException or JsonException or InvalidTimeZoneException
            )
        {
            throw BackupArchive.Invalid();
        }
    }

    private static void Automation(BackupSnapshot snapshot)
    {
        Require(snapshot.Routines.Length <= RoutineRules.MaximumCount);
        var schedules = new Dictionary<Guid, RoutineDefinition>();
        foreach (var row in snapshot.Routines)
        {
            Require(row is not null && Text(row.Definition, 4096));
            var schedule = JsonSerializer.Deserialize<RoutineDefinition>(row.Definition, ArchiveJson.Nested);
            Require(schedule != null && row.Id == schedule.Id && row.Version == schedule.Version);
            Require(schedule.Version > 0 && Utc(schedule.NextUtc) && Text(schedule.Name, 80));
            Require(schedules.TryAdd(row.Id, schedule));
            // Check the schedule with the same rules used by the editor, without rescheduling the row.
            RoutineRules.Prepare(
                row.Id,
                row.Version - 1,
                schedule.Kind,
                schedule.Name,
                schedule.Cron,
                schedule.Zone,
                schedule.Paused,
                DateTimeOffset.UnixEpoch
            );
        }

        var ids = new HashSet<Guid>();
        var occurrences = new HashSet<(Guid, long)>();
        foreach (var run in snapshot.Runs)
        {
            Require(run != null && run.Id != Guid.Empty && ids.Add(run.Id));
            Require(schedules.TryGetValue(run.RoutineId, out var routine));
            Require(
                Utc(run.ScheduledUtc) && occurrences.Add((run.RoutineId, Microseconds(run.ScheduledUtc)))
            );
            Require(run.Status is "queued" or "completed" or "failed" or "cancelled");
            Require(
                run.FinishedUtc is { } finish ? Utc(finish) && run.Status != "queued" : run.Status == "queued"
            );
            Require(
                run.Result == null
                    ? run.Status != "completed"
                    : run.Status == "completed" && Text(run.Result, 2048)
            );
            Require(Text(run.Ticket, 2048));
            var ticket = JsonSerializer.Deserialize<RunTicket>(run.Ticket, ArchiveJson.Nested);
            Require(ticket != null && ticket.RoutineId == run.RoutineId);
            Require(ticket.Version > 0 && ticket.Version <= routine.Version);
            Require(ticket.Kind == routine.Kind);
            Require(
                Text(ticket.Zone, 128)
                    && TimeZoneInfo.TryFindSystemTimeZoneById(ticket.Zone, out var zone)
                    && (zone.HasIanaId || ticket.Zone == "UTC")
            );
            Require(ticket.Version < routine.Version || ticket.Zone == routine.Zone);
            // PostgreSQL timestamps truncate the last 100 ns digit of the embedded ticket.
            Require(Microseconds(ticket.AtUtc) == Microseconds(run.ScheduledUtc));
        }
    }

    private static void Activity(BackupSnapshot snapshot)
    {
        var ids = new HashSet<Guid>();
        var interactions = new HashSet<Guid>();
        foreach (var entry in snapshot.Activity)
        {
            Require(entry != null && entry.Id != Guid.Empty && ids.Add(entry.Id));
            Require(entry.Source is "mcp" or "api" or "web");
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
                Require(
                    entry.Action
                        is "task_update"
                            or "task_delete"
                            or "task_completion"
                            or "task_complete_day"
                            or "event_update"
                            or "event_delete"
                            or "event_completion"
                            or "question_update"
                            or "question_delete"
                            or "routine_update"
                            or "run_cancel"
                );
                ActivityChanges.Decode(entry.ChangesJson);
            }
            if (entry.Action != "activity_append")
            {
                Require(entry.InteractionId == null && (entry.Source == "mcp" || entry.ChangesJson != null));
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

    private static bool Text(string value, int limit) => value.Length <= limit && !value.Contains('\0');

    private static bool Utc(DateTimeOffset instant) =>
        instant.Offset == TimeSpan.Zero
        && instant != DateTimeOffset.MinValue
        && instant != DateTimeOffset.MaxValue;

    private static long Microseconds(DateTimeOffset instant) =>
        instant.UtcTicks / TimeSpan.TicksPerMicrosecond;

    private static void Require([DoesNotReturnIf(false)] bool valid)
    {
        if (!valid)
        {
            throw BackupArchive.Invalid();
        }
    }
}
