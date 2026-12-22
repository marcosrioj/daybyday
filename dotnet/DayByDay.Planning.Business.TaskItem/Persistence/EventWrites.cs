using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

internal sealed partial class EventStore
{
    private static async Task Save(PlanningDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ApiErrorException.Conflict;
        }
    }

    private void Record(
        PlanningDbContext db,
        EventEntry row,
        string operation,
        Guid operationId,
        string? before,
        DateTimeOffset now
    ) =>
        PlanningHistory.Add(
            db,
            UserId,
            PlanningHistory.Event,
            row.Id,
            row.Version,
            operation,
            operationId,
            WriteSource.Of(http),
            before,
            Snapshot(row),
            now,
            user.Agent
        );

    // ---- schedule ----

    private readonly record struct Slot(
        DateTimeOffset? StartUtc,
        DateTimeOffset? EndUtc,
        DateOnly? StartDate,
        DateOnly? EndDate
    );

    // Exactly one form: an all-day span (dueDate with an exclusive endDate) or a timed span (startUtc before endUtc).
    private static Slot Schedule(DateOnly? day, DateOnly? endDate, DateTimeOffset? start, DateTimeOffset? end)
    {
        if (day is { } first && first < DateOnly.MaxValue && start == null && end == null)
        {
            var last = endDate ?? first.AddDays(1);
            return last > first
                ? new(null, null, first, last)
                : throw EventRules.Invalid("endDate", "The end must be after the start.");
        }
        if (start is { } begin && end is { } finish && day == null && endDate == null)
        {
            return begin < finish
                ? new(begin.ToUniversalTime(), finish.ToUniversalTime(), null, null)
                : throw EventRules.Invalid("endUtc", "The end must be after the start.");
        }
        throw EventRules.Invalid(
            "startUtc",
            "Use startUtc with endUtc, or dueDate with an optional endDate."
        );
    }

    // ---- create ----

    public async Task<string> Create(CalendarCreateRequestDto draft, CancellationToken ct)
    {
        try
        {
            return await Insert(draft, ct);
        }
        catch (DbUpdateException error) when (SourceRows.Refused(error))
        {
            // The same request arrived twice at once and the other one was saved first. Its event is there now.
            return await Insert(draft, ct);
        }
    }

    // The event that a request already made, or the ID and source that a new one takes. See TaskStore.Claim.
    private async Task<(Guid? Existing, Guid Id, RecordSource? Source)> Claim(
        PlanningDbContext db,
        Guid id,
        RecordSource? named,
        string title,
        Slot slot,
        CancellationToken ct
    )
    {
        var source = named ?? RecordSource.Typed(title, (object?)slot.StartUtc ?? slot.StartDate);
        var ids = named?.Ids(UserId, PlanningHistory.Event) ?? [];
        var rows = await db
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && (
                    (row.Provider == source.Provider && row.ExternalId == source.ExternalId)
                    || ids.Contains(row.Id)
                )
            )
            .ToArrayAsync(ct);
        var existing =
            named != null
                ? rows.FirstOrDefault(row => row.DeletedUtc == null)?.Id
                : await Same(db, title, slot, ct);
        if (existing != null)
        {
            return (existing, default, null);
        }
        var holder = rows.FirstOrDefault(row =>
            row.Provider == source.Provider && row.ExternalId == source.ExternalId
        );
        if (holder is { ExternalEtag: null })
        {
            await db
                .Events.Where(row => row.Id == holder.Id)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.Provider, (string?)null)
                            .SetProperty(row => row.ExternalId, (string?)null),
                    ct
                );
        }
        return (
            null,
            named == null ? id : ids.Except(rows.Select(row => row.Id)).FirstOrDefault(id),
            holder?.ExternalEtag == null ? source : null
        );
    }

    // An event with the title and start of a typed request answers it, wherever that event came from.
    private async Task<Guid?> Same(PlanningDbContext db, string title, Slot slot, CancellationToken ct)
    {
        var rows = await db
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.DeletedUtc == null
                && !row.Cancelled
                && row.SeriesId == null
                && row.StartUtc == slot.StartUtc
                && row.StartDate == slot.StartDate
            )
            .Select(row => new { row.Id, row.Title })
            .ToArrayAsync(ct);
        var name = RecordSource.Name(title);
        return rows.FirstOrDefault(row => RecordSource.Name(row.Title) == name)?.Id;
    }

    private async Task<string> Insert(CalendarCreateRequestDto draft, CancellationToken ct)
    {
        ops.Creating();
        if (
            !Guid.TryParseExact(draft.Id, "N", out var id)
            || id == Guid.Empty
            || id.ToString("N") != draft.Id
        )
        {
            throw EventRules.Invalid("id", "Use a new 32-character lowercase UUID without dashes.");
        }
        var zone = EventRules.Zone(draft.Zone);
        var slot = Schedule(draft.DueDate, draft.EndDate, draft.StartUtc, draft.EndUtc);
        var rule = RecurrenceOptions.Rule(draft, zone);
        var (mode, reminders) = EventRules.Reminders(draft.ReminderMode, draft.Reminders);
        var title = EventRules.Title(draft.Title);
        var named = RecordSource.Named(draft.Provider, draft.ExternalId, EventRules.Invalid);
        await using var db = await Open(ct);
        await using var guard = await PlanningQuota.Begin(db, UserId, limits is { Events: > 0 }, ct);
        var existing = await db
            .Events.AsNoTracking()
            .Where(row => row.Id == id)
            .Select(row => row.UserId)
            .ToArrayAsync(ct);
        if (existing.Length > 0)
        {
            // The same ID again is a retry of an earlier create. Another user's ID is never reused.
            return existing[0] == UserId ? id.ToString("N") : throw ApiErrorException.Conflict;
        }
        var (same, own, source) = await Claim(db, id, named, title, slot, ct);
        if (same != null)
        {
            return ops.Found(same.Value.ToString("N"));
        }
        // A user keeps a bounded number of events, counted under the user's quota lock. A retry above never counts.
        if (
            limits is { Events: > 0 }
            && await db.Events.CountAsync(
                row => row.UserId == UserId && row.DeletedUtc == null && row.SeriesId == null,
                ct
            ) >= limits.Events
        )
        {
            throw new ApiErrorException("event_limit", 409);
        }
        var calendar = await PrimaryCalendar(db, true, ct);
        var now = clock.GetUtcNow();
        var row = new EventEntry
        {
            Id = own,
            UserId = UserId,
            CalendarId = calendar.Id,
            Title = title,
            Description = EventRules.Description(draft.Description),
            Location = EventRules.Location(draft.Location),
            StartUtc = slot.StartUtc,
            EndUtc = slot.EndUtc,
            StartDate = slot.StartDate,
            EndDate = slot.EndDate,
            Zone = slot.StartUtc != null ? draft.Zone : null,
            RecurrenceRule = rule,
            Visibility = EventRules.Visibility(draft.Visibility),
            Transparency = EventRules.Transparency(draft.Transparency),
            ColorId = EventRules.Colour(draft.ColorId),
            ReminderMode = mode,
            RemindersJson = PlanningJson.Write(reminders),
            AttendeesJson = PlanningJson.Write(EventRules.Attendees(draft.Attendees)),
            // A copy of an event from another calendar often has its link only in the text.
            MeetingLink = EventRules.MeetingLink(draft.MeetingLink)
                ?? (named == null ? null : MeetingLinks.Find(draft.Location, draft.Description)),
            Source = WriteSource.Of(http),
            Provider = source?.Provider,
            ExternalId = source?.ExternalId,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = calendar.ExternalId == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
        db.Events.Add(row);
        Record(db, row, "create", ops.Next(), null, now);
        await Save(db, ct);
        if (guard != null)
        {
            await guard.CommitAsync(ct);
        }
        if (log != null)
        {
            await log.Record("event_create", LogTarget(row), SourceRows.Log(named));
        }
        return row.Id.ToString("N");
    }

    // ---- edit ----

    public async Task<(string Id, string Etag)> Edit(
        string id,
        string? etag,
        EventEdit edit,
        string action,
        string operation,
        CancellationToken ct
    )
    {
        await using var db = await Open(ct);
        var target = await Resolve(db, id, true, ct);
        var current = EtagOf(target.Stored, target.Series);
        if (etag != current)
        {
            throw ApiErrorException.Conflict;
        }
        var isMasterId =
            target.Series != null && target.Stored?.Id == target.Series.Id
            || (
                target.Series != null
                && target.Stored == null
                && target.KeyUtc == null
                && target.KeyDate == null
            );
        var scope = edit.Scope == "auto" ? (isMasterId ? "series" : "occurrence") : edit.Scope;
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
        EventEntry row;
        string? before;
        if (scope == "series")
        {
            row = target.Series ?? target.Stored!;
            before = Snapshot(row);
        }
        else if (target.Stored != null)
        {
            row = target.Stored;
            before = Snapshot(row);
        }
        else
        {
            row = Materialize(db, target.Series!, target.KeyUtc, target.KeyDate, now);
            before = null;
        }
        if (row.ReadOnly)
        {
            throw new ApiErrorException("event_read_only");
        }
        var fields = Fields.Of(row);
        var seriesRow = scope == "series" && row.RecurrenceRule != null;
        Apply(row, edit, seriesRow);
        if (before == null)
        {
            // A new exception is recorded as a creation, so an undo returns the occurrence to the series.
            row.UpdatedUtc = now;
            Record(db, row, "create", operationId, null, now);
        }
        else
        {
            row.Version++;
            row.UpdatedUtc = now;
            row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
            Record(db, row, operation, operationId, before, now);
        }
        if (seriesRow && edit.ChangesSchedule)
        {
            await DropExceptions(db, row, now, operationId, ct);
        }
        await Save(db, ct);
        if (log != null)
        {
            await log.Record(action, LogTarget(row), fields.Changes(Fields.Of(row)));
        }
        return (IdOf(row), EtagOfSaved(row));
    }

    private static string EtagOfSaved(EventEntry row) => Etags.Of(row.Version);

    // The name of an event, or of one date of a series, in the activity log.
    internal static string LogTarget(EventEntry row) => "primary event=" + IdOf(row);

    private static string IdOf(EventEntry row) =>
        row.SeriesId != null
            ? EventRules.OccurrenceId(row.SeriesId.Value, row.OriginalStartUtc, row.OriginalStartDate)
            : row.Id.ToString("N");

    private EventEntry Materialize(
        PlanningDbContext db,
        EventEntry master,
        DateTimeOffset? keyUtc,
        DateOnly? keyDate,
        DateTimeOffset now
    )
    {
        var length = master.StartUtc != null ? master.EndUtc!.Value - master.StartUtc.Value : TimeSpan.Zero;
        var span =
            master.StartDate != null ? master.EndDate!.Value.DayNumber - master.StartDate.Value.DayNumber : 0;
        var row = new EventEntry
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            CalendarId = master.CalendarId,
            Title = master.Title,
            Description = master.Description,
            Location = master.Location,
            StartUtc = keyUtc,
            EndUtc = keyUtc + length,
            StartDate = keyDate,
            EndDate = keyDate?.AddDays(span),
            Zone = master.Zone,
            SeriesId = master.Id,
            OriginalStartUtc = keyUtc,
            OriginalStartDate = keyDate,
            Visibility = master.Visibility,
            Transparency = master.Transparency,
            ColorId = master.ColorId,
            ReminderMode = master.ReminderMode,
            RemindersJson = master.RemindersJson,
            AttendeesJson = master.AttendeesJson,
            MeetingLink = master.MeetingLink,
            WebLink = master.WebLink,
            ReadOnly = master.ReadOnly,
            Source = WriteSource.Of(http),
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = master.ExternalEtag == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
        db.Events.Add(row);
        return row;
    }

    // A change to the series' times or rule makes its exceptions meaningless, so they are removed with a record.
    private async Task DropExceptions(
        PlanningDbContext db,
        EventEntry series,
        DateTimeOffset now,
        Guid operationId,
        CancellationToken ct
    )
    {
        var rows = await db
            .Events.Where(row => row.UserId == UserId && row.SeriesId == series.Id && row.DeletedUtc == null)
            .ToArrayAsync(ct);
        foreach (var row in rows)
        {
            var before = Snapshot(row);
            row.DeletedUtc = now;
            row.Version++;
            row.UpdatedUtc = now;
            Record(db, row, "delete", operationId, before, now);
        }
    }

    private void Apply(EventEntry row, EventEdit edit, bool series)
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
            ApplySchedule(row, edit);
        }
        if (edit.Recurrence.Set)
        {
            if (!series)
            {
                if (edit.Recurrence.Value is not (null or "none"))
                {
                    throw EventRules.Invalid(
                        "recurrence",
                        "Change the repeat rule on the series, not on one occurrence."
                    );
                }
            }
            else
            {
                row.RecurrenceRule = Rule(row, edit);
            }
        }
        else if (series && row.RecurrenceRule != null && edit.ChangesSchedule)
        {
            RecurrenceCheck(row);
        }
    }

    private static void RecurrenceCheck(EventEntry row)
    {
        if (RecurrenceRule.TryParse(row.RecurrenceRule) is null)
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

    private static void ApplySchedule(EventEntry row, EventEdit edit)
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
        var slot = Schedule(day, end, start, finish);
        row.StartUtc = slot.StartUtc;
        row.EndUtc = slot.EndUtc;
        row.StartDate = slot.StartDate;
        row.EndDate = slot.EndDate;
        if (slot.StartUtc != null)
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

    public Task<(string Id, string Etag)> Update(
        string id,
        CalendarUpdateRequestDto request,
        CancellationToken ct
    )
    {
        if (request.Id != id || request.Recurrence != "none")
        {
            throw EventRules.Invalid(
                "recurrence",
                "Use recurrence none. Change a series with event_update scope series."
            );
        }
        _ = EventRules.Zone(request.Zone);
        return Edit(id, request.Etag, EventEdit.From(request), "event_update", "update", ct);
    }

    public Task<(string Id, string Etag)> Patch(string id, EventPatchDto patch, CancellationToken ct) =>
        Edit(
            id,
            patch.Etag ?? throw EventRules.Invalid("etag", "Send the etag of the event you read."),
            EventEdit.From(patch),
            "event_update",
            "update",
            ct
        );

    public async Task<string> UpdateId(string id, CalendarUpdateRequestDto request, CancellationToken ct) =>
        (await Update(id, request, ct)).Id;

    public async Task<string> PatchEtag(string id, EventPatchDto patch, CancellationToken ct) =>
        (await Patch(id, patch, ct)).Etag;

    // ---- completion ----

    public async Task<string> SetCompletion(
        string id,
        CalendarCompletionRequestDto request,
        CancellationToken ct
    )
    {
        await using var db = await Open(ct);
        var target = await Resolve(db, id, true, ct);
        if (EtagOf(target.Stored, target.Series) != request.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        var isSeries =
            target.Series != null && target.Stored?.Id == target.Series.Id
            || (
                target.Series != null
                && target.Stored == null
                && target.KeyUtc == null
                && target.KeyDate == null
            );
        if (isSeries)
        {
            throw EventRules.Invalid("id", "Complete one occurrence, not the whole series.");
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        var created = target.Stored == null;
        var row = target.Stored ?? Materialize(db, target.Series!, target.KeyUtc, target.KeyDate, now);
        if (row.ReadOnly)
        {
            throw new ApiErrorException("event_read_only");
        }
        var before = created ? null : Snapshot(row);
        var was = row.Completed;
        row.Completed = request.Completed;
        row.UpdatedUtc = now;
        if (created)
        {
            Record(db, row, "create", operationId, null, now);
        }
        else
        {
            row.Version++;
            row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
            Record(db, row, request.Completed ? "complete" : "reopen", operationId, before, now);
        }
        await Save(db, ct);
        if (log != null)
        {
            await log.Record(
                "event_completion",
                LogTarget(row),
                new FieldChange(
                    "Status",
                    was ? "Completed" : "Open",
                    request.Completed ? "Completed" : "Open"
                )
            );
        }
        return IdOf(row);
    }

    // ---- delete ----

    // Whether an earlier item of the same batch deleted this event, as an occurrence goes with its series.
    private async Task<bool> Gone(PlanningDbContext db, string id, CancellationToken ct)
    {
        var occurrence = EventRules.TryOccurrence(id, out var key, out var startUtc, out var startDate);
        return ops.Current is { } batch
            && (occurrence || Guid.TryParse(id, out key))
            && await db.RecordVersions.AnyAsync(
                step =>
                    step.UserId == UserId
                    && step.OperationId == batch
                    && step.Operation == "delete"
                    && (
                        step.RecordId == key
                        || db.Events.Any(row =>
                            row.Id == step.RecordId
                            && row.SeriesId == key
                            && row.OriginalStartUtc == startUtc
                            && row.OriginalStartDate == startDate
                        )
                    ),
                ct
            );
    }

    public async Task<bool> Delete(string id, string etag, CancellationToken ct)
    {
        await using var db = await Open(ct);
        if (await Gone(db, id, ct))
        {
            return true;
        }
        var target = await Resolve(db, id, true, ct);
        if (EtagOf(target.Stored, target.Series) != etag)
        {
            throw ApiErrorException.Conflict;
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        var isSeries =
            target.Series != null && target.Stored?.Id == target.Series.Id
            || (
                target.Series != null
                && target.Stored == null
                && target.KeyUtc == null
                && target.KeyDate == null
            );
        EventEntry reported;
        if (isSeries)
        {
            reported = target.Series!;
            if (reported.ReadOnly)
            {
                throw new ApiErrorException("event_read_only");
            }
            var fields = Fields.Of(reported);
            await DropExceptions(db, reported, now, operationId, ct);
            Remove(db, reported, now, operationId);
            await Save(db, ct);
            await LogDelete(reported, fields);
            return true;
        }
        if (target.Stored is { } stored && target.Series == null)
        {
            if (stored.ReadOnly)
            {
                throw new ApiErrorException("event_read_only");
            }
            var fields = Fields.Of(stored);
            Remove(db, stored, now, operationId);
            await Save(db, ct);
            await LogDelete(stored, fields);
            return true;
        }
        // One occurrence is cancelled. Its exception row stays so the series does not produce it again.
        var cancelled = target.Stored ?? Materialize(db, target.Series!, target.KeyUtc, target.KeyDate, now);
        if (cancelled.ReadOnly)
        {
            throw new ApiErrorException("event_read_only");
        }
        var fieldsBefore = Fields.Of(cancelled);
        if (target.Stored == null)
        {
            cancelled.Cancelled = true;
            Record(db, cancelled, "delete", operationId, null, now);
        }
        else
        {
            var before = Snapshot(cancelled);
            cancelled.Cancelled = true;
            cancelled.Version++;
            cancelled.UpdatedUtc = now;
            cancelled.SyncState = SyncStates.AfterLocalEdit(cancelled.ExternalEtag, cancelled.SyncState);
            Record(db, cancelled, "delete", operationId, before, now);
        }
        await Save(db, ct);
        await LogDelete(cancelled, fieldsBefore);
        return true;
    }

    private void Remove(PlanningDbContext db, EventEntry row, DateTimeOffset now, Guid operationId)
    {
        var before = Snapshot(row);
        row.DeletedUtc = now;
        row.Version++;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
        Record(db, row, "delete", operationId, before, now);
    }

    private async Task LogDelete(EventEntry row, Fields fields)
    {
        if (log != null)
        {
            await log.Record("event_delete", LogTarget(row), fields.Changes(null));
        }
    }

    // ---- change log fields ----

    internal sealed record Fields(
        string Title,
        string Description,
        string? Start,
        string? End,
        string? Zone,
        string Location,
        string Visibility,
        string Transparency,
        string? Recurrence,
        string? Meeting,
        string? Colour,
        string Reminders,
        string Attendees
    )
    {
        private static string? Day(DateOnly? day) =>
            day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string? Instant(DateTimeOffset? time) =>
            time?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF' UTC'", CultureInfo.InvariantCulture);

        private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;

        public static Fields Of(EventEntry row) =>
            new(
                row.Title,
                row.Description,
                Day(row.StartDate) ?? Instant(row.StartUtc),
                Day(row.EndDate) ?? Instant(row.EndUtc),
                row.Zone,
                row.Location,
                row.Visibility,
                row.Transparency,
                row.RecurrenceRule,
                row.MeetingLink,
                row.ColorId,
                row.ReminderMode == "custom"
                    ? string.Join(
                        ", ",
                        PlanningJson
                            .EventReminders(row.RemindersJson)
                            .Select(item => $"{item.Method} {item.Minutes} min before")
                    )
                    : row.ReminderMode,
                row.AttendeesJson
            );

        public FieldChange[] Changes(Fields? after) =>
            [
                new("Title", Text(Title), Text(after?.Title)),
                new("Description", Text(Description), Text(after?.Description)),
                new("Start", Start, after?.Start),
                new("End (exclusive for all-day)", End, after?.End),
                new("Time zone", Zone, after?.Zone),
                new("Location", Text(Location), Text(after?.Location)),
                new("Visibility", Visibility, after?.Visibility),
                new("Transparency", Transparency, after?.Transparency),
                new("Repeat rule", Recurrence, after?.Recurrence),
                new("Meeting link", Meeting, after?.Meeting),
                new("Colour", Colour, after?.Colour),
                new("Reminders", Reminders, after?.Reminders),
                Guests(after),
            ];

        // The log counts the guests and never keeps their addresses, so it says when only the people are different.
        private FieldChange Guests(Fields? after)
        {
            static string? Count(string? json) =>
                json != null && PlanningJson.Attendees(json).Length is > 0 and var count
                    ? count.ToString(CultureInfo.InvariantCulture)
                    : null;
            var before = Count(Attendees);
            var now = Count(after?.Attendees);
            return new(
                "Attendees",
                before,
                now != null && now == before && after!.Attendees != Attendees ? now + " (list changed)" : now
            );
        }
    }
}
