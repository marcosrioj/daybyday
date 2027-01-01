using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.EditEvent;

internal sealed class EditEventCommandHandler(
    EventStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<EditEventCommand, RecordEditResult>
{
    public async Task<RecordEditResult> Handle(EditEventCommand command, CancellationToken ct)
    {
        var edit = command.Edit;
        await using var db = await store.Open(ct);
        var target = await store.Resolve(db, command.Id, true, ct);
        if (command.Etag != target.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        var scope = edit.Scope == "auto" ? (target.IsSeries ? "series" : "occurrence") : edit.Scope;
        if (scope is not ("occurrence" or "series"))
        {
            throw EventRules.Invalid("scope", "Use occurrence or series.");
        }
        if (target.Series == null && scope == "series")
        {
            scope = "occurrence";
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        // The series, the stored event or, for a date of the series that nothing changed yet, a new exception.
        var stored = scope == "series" ? target.Series : target.Stored;
        var before = stored == null ? null : EventStore.Snapshot(stored);
        var row = stored ?? store.Materialize(db, target.Series!, target.KeyUtc, target.KeyDate, now);
        if (row.ReadOnly)
        {
            throw new ApiErrorException("event_read_only");
        }
        var fields = EventFields.Of(row);
        var series = scope == "series" && row.RecurrenceRule != null;
        Apply(row, edit, series);
        row.UpdatedUtc = now;
        if (before == null)
        {
            // A new exception is recorded as a creation, so an undo returns the occurrence to the series.
            store.Record(db, row, "create", operationId, null, now);
        }
        else
        {
            row.Version++;
            row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
            store.Record(db, row, "update", operationId, before, now);
        }
        if (series && edit.ChangesSchedule)
        {
            await store.DropExceptions(db, row, now, operationId, ct);
        }
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            await log.Record(
                "event_update",
                EventStore.LogTarget(row),
                [.. fields.Changes(EventFields.Of(row)), .. ops.Activity]
            );
        }
        return new(EventStore.IdOf(row), Etags.Of(row.Version));
    }

    private static void Apply(EventEntry row, EventEdit edit, bool series)
    {
        if (edit.Title.Set)
        {
            row.Title = EventRules.Title(edit.Title.Value);
        }
        if (edit.Description.Set)
        {
            row.Description = EventRules.Description(edit.Description.Value);
        }
        if (edit.Append.Set && !string.IsNullOrEmpty(edit.Append.Value))
        {
            var glue = row.Description.Length == 0 || row.Description.EndsWith('\n') ? "" : "\n";
            row.Description = EventRules.Description(row.Description + glue + edit.Append.Value);
        }
        if (edit.Location.Set)
        {
            row.Location = EventRules.Location(edit.Location.Value);
        }
        if (edit.Visibility.Set)
        {
            row.Visibility = EventRules.Visibility(edit.Visibility.Value);
        }
        if (edit.Transparency.Set)
        {
            row.Transparency = EventRules.Transparency(edit.Transparency.Value);
        }
        if (edit.ColorId.Set)
        {
            row.ColorId = EventRules.Colour(edit.ColorId.Value);
        }
        if (edit.ReminderMode.Set || edit.Reminders.Set)
        {
            var reminders = edit.Reminders.Set
                ? edit.Reminders.Value
                : PlanningJson.EventReminders(row.RemindersJson);
            var mode =
                edit.ReminderMode.Set ? edit.ReminderMode.Value
                : edit.Reminders.Set ? (reminders is { Length: > 0 } ? "custom" : "default")
                : row.ReminderMode;
            var (checkedMode, checkedReminders) = EventRules.Reminders(mode, reminders);
            row.ReminderMode = checkedMode;
            row.RemindersJson = PlanningJson.Write(checkedReminders);
        }
        if (edit.Attendees.Set)
        {
            row.AttendeesJson = PlanningJson.Write(EventRules.Attendees(edit.Attendees.Value));
        }
        if (edit.MeetingLink.Set)
        {
            row.MeetingLink = EventRules.MeetingLink(edit.MeetingLink.Value);
        }
        if (edit.DueDate.Set || edit.EndDate.Set || edit.StartUtc.Set || edit.EndUtc.Set || edit.Zone.Set)
        {
            Reschedule(row, edit);
        }
        if (edit.Recurrence.Set)
        {
            if (series)
            {
                row.RecurrenceRule = Rule(row, edit);
            }
            else if (edit.Recurrence.Value is not (null or "none"))
            {
                throw EventRules.Invalid(
                    "recurrence",
                    "Change the repeat rule on the series, not on one occurrence."
                );
            }
        }
        else if (series && edit.ChangesSchedule && RecurrenceRule.TryParse(row.RecurrenceRule) is null)
        {
            throw EventRules.Invalid("recurrence", "The repeat rule is not valid.");
        }
    }

    private static string? Rule(EventEntry row, EventEdit edit)
    {
        var text = edit.Recurrence.Value;
        if (string.IsNullOrWhiteSpace(text) || text == "none")
        {
            return null;
        }
        if (text.Contains('=') || text.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase))
        {
            _ = RecurrenceRule.TryParse(text)
                ?? throw EventRules.Invalid("recurrence", "Use a daily, weekly, monthly or yearly RRULE.");
            return text.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase) ? text : "RRULE:" + text;
        }
        var zone = EventRules.Zone(row.Zone ?? "UTC");
        var probe = new CalendarCreateRequestDto(
            "",
            "",
            "",
            row.Zone ?? "UTC",
            row.StartDate,
            row.EndDate,
            row.StartUtc,
            row.EndUtc,
            text,
            null,
            null,
            null,
            null,
            null,
            null,
            edit.Interval,
            edit.Count,
            edit.Until,
            edit.Days
        );
        return RecurrenceOptions.Rule(probe, zone);
    }

    // A new start keeps the length of the event unless the end is sent too.
    private static void Reschedule(EventEntry row, EventEdit edit)
    {
        var day = row.StartDate;
        var end = row.EndDate;
        var start = row.StartUtc;
        var finish = row.EndUtc;
        var length = start != null ? finish!.Value - start.Value : TimeSpan.Zero;
        var span = day != null ? end!.Value.DayNumber - day.Value.DayNumber : 1;
        if (edit.DueDate.Set)
        {
            day = edit.DueDate.Value;
            if (day != null)
            {
                start = null;
                finish = null;
                if (!edit.EndDate.Set)
                {
                    end = null;
                }
            }
        }
        if (edit.StartUtc.Set)
        {
            start = edit.StartUtc.Value;
            if (start != null)
            {
                day = null;
                end = null;
                if (!edit.EndUtc.Set)
                {
                    finish = start + (length > TimeSpan.Zero ? length : TimeSpan.FromHours(1));
                }
            }
        }
        if (edit.EndDate.Set)
        {
            end = edit.EndDate.Value;
        }
        if (edit.EndUtc.Set)
        {
            finish = edit.EndUtc.Value;
        }
        if (day != null && !edit.EndDate.Set && end == null)
        {
            end = day.Value.AddDays(Math.Max(span, 1));
        }
        (row.StartUtc, row.EndUtc, row.StartDate, row.EndDate) = EventSlot.Of(day, end, start, finish);
        if (row.StartUtc != null)
        {
            var zone = edit.Zone.Set ? edit.Zone.Value : row.Zone;
            _ = EventRules.Zone(zone);
            row.Zone = zone;
        }
        else
        {
            row.Zone = null;
        }
    }
}
