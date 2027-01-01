using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateEvent;

// One source makes one event. A request for an event that is already there answers that event and creates nothing.
internal sealed class CreateEventCommandHandler(
    EventStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null,
    UserLimits? limits = null
) : IRequestHandler<CreateEventCommand, string>
{
    public async Task<string> Handle(CreateEventCommand command, CancellationToken ct)
    {
        try
        {
            return await Create(command.Request, ct);
        }
        catch (DbUpdateException error) when (SourceRows.Refused(error))
        {
            // The same request arrived twice at once and the other one was saved first. Its event is there now.
            return await Create(command.Request, ct);
        }
    }

    private async Task<string> Create(CalendarCreateRequestDto draft, CancellationToken ct)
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
        var slot = EventSlot.Of(draft.DueDate, draft.EndDate, draft.StartUtc, draft.EndUtc);
        var rule = RecurrenceOptions.Rule(draft, zone);
        var (mode, reminders) = EventRules.Reminders(draft.ReminderMode, draft.Reminders);
        var title = EventRules.Title(draft.Title);
        var named = RecordSource.Named(draft.Provider, draft.ExternalId, EventRules.Invalid);
        await using var db = await store.Open(ct);
        await using var guard = await PlanningQuota.Begin(db, store.UserId, limits is { Events: > 0 }, ct);
        var existing = await db
            .Events.AsNoTracking()
            .Where(row => row.Id == id)
            .Select(row => row.UserId)
            .ToArrayAsync(ct);
        if (existing.Length > 0)
        {
            // The same ID again is a retry of an earlier create. Another user's ID is never reused.
            return existing[0] == store.UserId ? id.ToString("N") : throw ApiErrorException.Conflict;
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
                row => row.UserId == store.UserId && row.DeletedUtc == null && row.SeriesId == null,
                ct
            ) >= limits.Events
        )
        {
            throw new ApiErrorException("event_limit", 409);
        }
        var calendar = await PrimaryCalendar(db, ct);
        var now = clock.GetUtcNow();
        var row = new EventEntry
        {
            Id = own,
            UserId = store.UserId,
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
            Source = store.Source,
            Provider = source?.Provider,
            ExternalId = source?.ExternalId,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = calendar.ExternalId == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
        db.Events.Add(row);
        store.Record(db, row, "create", ops.Next(), null, now);
        await PlanningWrites.Save(db, ct);
        if (guard != null)
        {
            await guard.CommitAsync(ct);
        }
        if (log != null)
        {
            await log.Record(
                "event_create",
                EventStore.LogTarget(row),
                [.. SourceRows.Log(named), .. ops.Activity]
            );
        }
        return row.Id.ToString("N");
    }

    // The event that a request already made, or the ID and source that a new one takes. The holder of a source follows
    // the same rules as a task in CreateTask.
    private async Task<(Guid? Existing, Guid Id, RecordSource? Source)> Claim(
        PlanningDbContext db,
        Guid id,
        RecordSource? named,
        string title,
        EventSlot slot,
        CancellationToken ct
    )
    {
        var source = named ?? RecordSource.Typed(title, (object?)slot.StartUtc ?? slot.StartDate);
        var ids = named?.Ids(store.UserId, PlanningHistory.Event) ?? [];
        var rows = await db
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == store.UserId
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
    private async Task<Guid?> Same(PlanningDbContext db, string title, EventSlot slot, CancellationToken ct)
    {
        var rows = await db
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == store.UserId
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

    // The primary calendar belongs to the user. The first event of a new user makes it.
    private async Task<CalendarEntry> PrimaryCalendar(PlanningDbContext db, CancellationToken ct)
    {
        var calendar = await db.Calendars.FirstOrDefaultAsync(
            row => row.UserId == store.UserId && row.Primary && row.DeletedUtc == null,
            ct
        );
        if (calendar != null)
        {
            return calendar;
        }
        var now = clock.GetUtcNow();
        calendar = new CalendarEntry
        {
            Id = Guid.NewGuid(),
            UserId = store.UserId,
            Title = "Calendar",
            Zone = "UTC",
            Primary = true,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = SyncStates.LocalOnly,
        };
        db.Calendars.Add(calendar);
        await PlanningWrites.Save(db, ct);
        return calendar;
    }
}
