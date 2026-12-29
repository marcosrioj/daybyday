using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// What the handlers of events share: finding an event, a series or an occurrence of the current user, the events of a
// span of days, mapping a row and the history step that every write adds. The flow of an action is in its handler.
internal sealed class EventStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    IHttpContextAccessor http
)
{
    public Guid UserId => user.UserId;

    // The channel of a new event: web, mcp, mail, sms or system.
    public string Source => user.Source ?? WriteSource.Of(http);

    public async Task<PlanningDbContext> Open(CancellationToken ct) => await factory.CreateDbContextAsync(ct);

    internal static ApiErrorException Missing() => new("calendar_event_missing", 404);

    // ---- lookups ----

    private IQueryable<EventEntry> Mine(PlanningDbContext db, bool tracked = false) =>
        (tracked ? db.Events : db.Events.AsNoTracking()).Where(row =>
            row.UserId == UserId && row.DeletedUtc == null
        );

    // A target is a stored event, a series, or one occurrence named by series ID and original start.
    // The occurrence may be unmaterialized: no exception row exists until it is edited, completed or cancelled.
    internal sealed record Target(
        EventEntry? Stored,
        EventEntry? Series,
        DateTimeOffset? KeyUtc,
        DateOnly? KeyDate
    )
    {
        // Whether the caller named the series itself rather than one of its occurrences.
        public bool IsSeries =>
            Series != null
            && (Stored?.Id == Series.Id || (Stored == null && KeyUtc == null && KeyDate == null));

        public string Etag => Stored != null ? Etags.Of(Stored.Version) : "s" + (Series?.Version ?? 0);
    }

    public async Task<Target> Resolve(PlanningDbContext db, string id, bool tracked, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 256)
        {
            throw Missing();
        }
        if (EventRules.TryOccurrence(id, out var seriesId, out var keyUtc, out var keyDate))
        {
            var series = await Mine(db, tracked)
                .FirstOrDefaultAsync(row => row.Id == seriesId && row.RecurrenceRule != null, ct)
                ?? throw Missing();
            var exception = await Mine(db, tracked)
                .FirstOrDefaultAsync(
                    row =>
                        row.SeriesId == seriesId
                        && (
                            keyUtc != null ? row.OriginalStartUtc == keyUtc : row.OriginalStartDate == keyDate
                        ),
                    ct
                );
            if (exception == null && !IsOccurrence(series, keyUtc, keyDate))
            {
                throw Missing();
            }
            return new(exception, series, keyUtc, keyDate);
        }
        EventEntry? row = null;
        if (Guid.TryParseExact(id, "N", out var guid) || Guid.TryParse(id, out guid))
        {
            row = await Mine(db, tracked).FirstOrDefaultAsync(item => item.Id == guid, ct);
        }
        row ??= await Mine(db, tracked).FirstOrDefaultAsync(item => item.ExternalId == id, ct);
        if (row == null)
        {
            throw Missing();
        }
        if (row.SeriesId != null)
        {
            var series = await Mine(db, tracked).FirstOrDefaultAsync(item => item.Id == row.SeriesId, ct);
            return new(row, series, row.OriginalStartUtc, row.OriginalStartDate);
        }
        return new(row, row.RecurrenceRule != null ? row : null, null, null);
    }

    // The events, series and occurrences that have these IDs now, read together. One that does not exist is left out.
    public async Task<List<EventInstance>> Find(PlanningDbContext db, string[] ids, CancellationToken ct)
    {
        var singles = new HashSet<Guid>();
        var dates = new HashSet<(Guid Series, DateTimeOffset? KeyUtc, DateOnly? KeyDate)>();
        foreach (var id in ids)
        {
            if (EventRules.TryOccurrence(id, out var series, out var keyUtc, out var keyDate))
            {
                dates.Add((series, keyUtc, keyDate));
            }
            else if (Guid.TryParse(id, out var single))
            {
                singles.Add(single);
            }
        }
        var parents = dates.Select(date => date.Series).ToHashSet();
        var heads = singles.Union(parents).ToArray();
        var rows = await Mine(db)
            .Where(row =>
                (row.SeriesId == null && heads.Contains(row.Id))
                || (row.SeriesId != null && parents.Contains(row.SeriesId.Value))
            )
            .ToArrayAsync(ct);
        var stored = rows.Where(row => row.SeriesId == null).ToDictionary(row => row.Id);
        var exceptions = rows.ToLookup(row => row.SeriesId);
        var targets = new List<Target>();
        foreach (var id in singles)
        {
            if (stored.GetValueOrDefault(id) is { } row)
            {
                targets.Add(new(row, row.RecurrenceRule != null ? row : null, null, null));
            }
        }
        foreach (var (id, keyUtc, keyDate) in dates)
        {
            if (stored.GetValueOrDefault(id) is not { RecurrenceRule: not null } series)
            {
                continue;
            }
            var exception = exceptions[id]
                .FirstOrDefault(row =>
                    keyUtc != null ? row.OriginalStartUtc == keyUtc : row.OriginalStartDate == keyDate
                );
            if (
                exception is { Cancelled: false }
                || (exception == null && IsOccurrence(series, keyUtc, keyDate))
            )
            {
                targets.Add(new(exception, series, keyUtc, keyDate));
            }
        }
        return [.. targets.Select(Instance)];
    }

    // True when the series really produces an occurrence with this original start.
    private static bool IsOccurrence(EventEntry series, DateTimeOffset? keyUtc, DateOnly? keyDate)
    {
        if (series.StartDate != null != (keyDate != null))
        {
            return false;
        }
        var from = keyDate ?? DateOnly.FromDateTime(keyUtc!.Value.UtcDateTime);
        return EventSchedule
            .Expand(
                series,
                keyUtc ?? DateTimeOffset.MinValue.AddYears(1),
                (keyUtc ?? DateTimeOffset.MaxValue.AddYears(-1)).AddSeconds(1),
                from.AddDays(-1),
                from.AddDays(1)
            )
            .Any(item => keyUtc != null ? item.StartUtc == keyUtc : item.StartDate == keyDate);
    }

    // The events, and the occurrences of every series, that touch the days from one date up to another.
    public async Task<List<EventInstance>> Window(
        PlanningDbContext db,
        DateOnly from,
        DateOnly to,
        string zoneId,
        CancellationToken ct
    )
    {
        EventRules.Range(from, to);
        var zone = EventRules.Zone(zoneId);
        var start = EventRules.ToUtc(from, TimeOnly.MinValue, zone);
        var end = EventRules.ToUtc(to, TimeOnly.MinValue, zone);
        var result = new List<EventInstance>();
        var singles = await Mine(db)
            .Where(row =>
                row.RecurrenceRule == null
                && row.SeriesId == null
                && (
                    (
                        row.StartUtc != null
                        && row.StartUtc < end
                        && (row.EndUtc > start || (row.EndUtc == row.StartUtc && row.StartUtc >= start))
                    ) || (row.StartDate != null && row.StartDate < to && row.EndDate > from)
                )
            )
            .OrderBy(row => row.StartUtc)
            .ThenBy(row => row.StartDate)
            .ThenBy(row => row.Id)
            .Take(EventRules.MaxEvents + 1)
            .ToArrayAsync(ct);
        result.AddRange(singles.Select(Single));

        var masters = await Mine(db)
            .Where(row =>
                row.RecurrenceRule != null
                && row.SeriesId == null
                && (
                    (row.StartUtc != null && row.StartUtc < end)
                    || (row.StartDate != null && row.StartDate < to)
                )
            )
            .OrderBy(row => row.Id)
            .Take(EventRules.MaxSeries + 1)
            .ToArrayAsync(ct);
        if (masters.Length > EventRules.MaxSeries)
        {
            throw EventRules.InvalidRange(
                "to",
                $"More than {EventRules.MaxSeries} repeating events start before it, which is more than one read covers."
            );
        }
        var ids = masters.Select(row => row.Id).ToArray();
        var exceptions =
            ids.Length == 0
                ? []
                : await Mine(db)
                    .Where(row => row.SeriesId != null && ids.Contains(row.SeriesId.Value))
                    .ToArrayAsync(ct);
        var lastDay = to.AddDays(-1);
        foreach (var master in masters)
        {
            var mine = exceptions.Where(row => row.SeriesId == master.Id).ToArray();
            foreach (var slot in EventSchedule.Expand(master, start, end, from, lastDay))
            {
                var overridden = mine.Any(row =>
                    slot.StartUtc != null
                        ? row.OriginalStartUtc == slot.StartUtc
                        : row.OriginalStartDate == slot.StartDate
                );
                if (!overridden)
                {
                    result.Add(Generated(master, slot));
                }
            }
            // An exception shows where it was moved to, not where it started. A cancelled one shows nowhere.
            foreach (var row in mine.Where(row => !row.Cancelled))
            {
                var inside =
                    row.StartUtc != null
                        ? row.StartUtc < end
                            && (row.EndUtc > start || (row.EndUtc == row.StartUtc && row.StartUtc >= start))
                        : row.StartDate < to && row.EndDate > from;
                if (inside)
                {
                    result.Add(Exception(master, row));
                }
            }
        }
        if (result.Count > EventRules.MaxEvents)
        {
            throw EventRules.InvalidRange(
                "to",
                $"These days hold more than {EventRules.MaxEvents} events. Use fewer days."
            );
        }
        return result
            .OrderBy(item =>
                item.StartUtc
                ?? new DateTimeOffset(item.StartDate!.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
            )
            .ThenBy(item => item.Row.Title, StringComparer.Ordinal)
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<Dictionary<Guid, int>> AttachmentCounts(
        PlanningDbContext db,
        IEnumerable<EventInstance> items,
        CancellationToken ct
    )
    {
        var ids = items.Select(item => item.Series?.Id ?? item.Row.Id).Distinct().ToArray();
        return ids.Length == 0
            ? []
            : await db
                .Attachments.AsNoTracking()
                .Where(file =>
                    file.UserId == UserId && file.OwnerKind == "event" && ids.Contains(file.OwnerId)
                )
                .GroupBy(file => file.OwnerId)
                .Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(group => group.Key, group => group.Count, ct);
    }

    // ---- mapping ----

    // An occurrence of a series shares the files of the series.
    public async Task<CalendarEventDto[]> Dtos(
        PlanningDbContext db,
        IReadOnlyCollection<EventInstance> items,
        CancellationToken ct
    )
    {
        var files = await AttachmentCounts(db, items, ct);
        return items
            .Select(item => ToDto(item, files.GetValueOrDefault(item.Series?.Id ?? item.Row.Id)))
            .ToArray();
    }

    private static CalendarEventDto ToDto(EventInstance item, int attachments)
    {
        var row = item.Row;
        var recurring = item.Series != null;
        return new(
            item.Id,
            item.Etag,
            row.Title,
            row.Description,
            item.StartDate,
            item.EndDate,
            item.StartUtc,
            item.EndUtc,
            recurring,
            row.ReadOnly,
            row.Location,
            row.Zone,
            row.Visibility,
            row.Transparency,
            row.ColorId,
            row.ReminderMode,
            PlanningJson.EventReminders(row.RemindersJson),
            item.Series?.Id.ToString("N"),
            row.WebLink,
            row.MeetingLink,
            PlanningJson.Attendees(row.AttendeesJson).Length,
            row.Completed,
            PlanningJson.Attendees(row.AttendeesJson),
            attachments,
            (item.Series ?? row).RecurrenceRule,
            row.SyncState,
            row.LastSyncedUtc,
            row.CalendarId.ToString("D")
        );
    }

    private static EventInstance Single(EventEntry row) =>
        new(
            row,
            null,
            row.Id.ToString("N"),
            Etags.Of(row.Version),
            row.StartUtc,
            row.EndUtc,
            row.StartDate,
            row.EndDate
        );

    private static EventInstance Generated(
        EventEntry master,
        (DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, DateOnly? StartDate, DateOnly? EndDate) slot
    ) =>
        new(
            master,
            master,
            EventRules.OccurrenceId(master.Id, slot.StartUtc, slot.StartDate),
            "s" + master.Version,
            slot.StartUtc,
            slot.EndUtc,
            slot.StartDate,
            slot.EndDate
        );

    private static EventInstance Exception(EventEntry master, EventEntry row) =>
        new(
            row,
            master,
            EventRules.OccurrenceId(master.Id, row.OriginalStartUtc, row.OriginalStartDate),
            Etags.Of(row.Version),
            row.StartUtc,
            row.EndUtc,
            row.StartDate,
            row.EndDate
        );

    // What a target reads as.
    internal static EventInstance Instance(Target target)
    {
        if (target.Stored is { } stored && target.Series is { } series && stored.Id != series.Id)
        {
            return stored.Cancelled ? throw Missing() : Exception(series, stored);
        }
        if (target.Stored is { } single && target.Series == null)
        {
            return Single(single);
        }
        if (target.Stored is { } head && target.Series is { } whole && head.Id == whole.Id)
        {
            // A series named by its own ID reads as the series: its first occurrence, with the series etag.
            return new(
                whole,
                whole,
                whole.Id.ToString("N"),
                Etags.Of(whole.Version),
                whole.StartUtc,
                whole.EndUtc,
                whole.StartDate,
                whole.EndDate
            );
        }
        var origin = target.Series!;
        var length = origin.StartUtc != null ? origin.EndUtc!.Value - origin.StartUtc.Value : TimeSpan.Zero;
        var span =
            origin.StartDate != null ? origin.EndDate!.Value.DayNumber - origin.StartDate.Value.DayNumber : 0;
        return Generated(
            origin,
            (target.KeyUtc, target.KeyUtc + length, target.KeyDate, target.KeyDate?.AddDays(span))
        );
    }

    // ---- history ----

    // The state a history step keeps, which is what an undo needs.
    internal static string Snapshot(EventEntry row) => JsonSerializer.Serialize(row, PlanningJson.Options);

    // The name of an event, or of one date of a series, in the activity log.
    internal static string LogTarget(EventEntry row) => "primary event=" + IdOf(row);

    internal static string IdOf(EventEntry row) =>
        row.SeriesId != null
            ? EventRules.OccurrenceId(row.SeriesId.Value, row.OriginalStartUtc, row.OriginalStartDate)
            : row.Id.ToString("N");

    public void Record(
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
            Source,
            before,
            Snapshot(row),
            now,
            user.Agent
        );

    // ---- one series ----

    // Stores one occurrence of a series as an exception, with the fields it has in the series.
    public EventEntry Materialize(
        PlanningDbContext db,
        EventEntry master,
        DateTimeOffset? keyUtc,
        DateOnly? keyDate,
        DateTimeOffset now
    )
    {
        var row = Occurrence(Guid.NewGuid(), master, keyUtc, keyDate, now);
        db.Events.Add(row);
        return row;
    }

    // One occurrence as a row of its own that says what its series says.
    public EventEntry Occurrence(
        Guid id,
        EventEntry master,
        DateTimeOffset? keyUtc,
        DateOnly? keyDate,
        DateTimeOffset now
    )
    {
        var length = master.StartUtc != null ? master.EndUtc!.Value - master.StartUtc.Value : TimeSpan.Zero;
        var span =
            master.StartDate != null ? master.EndDate!.Value.DayNumber - master.StartDate.Value.DayNumber : 0;
        return new()
        {
            Id = id,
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
            Source = Source,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = master.ExternalEtag == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
    }

    // Deletes the exceptions of a series, each with a history step. A change to the times or the rule of the series makes
    // them meaningless, and a deleted series takes them with it.
    public async Task DropExceptions(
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
}
