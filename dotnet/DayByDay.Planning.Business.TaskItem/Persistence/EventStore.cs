using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Reads and writes events in the local database. Every query filters by the current user.
internal sealed partial class EventStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    IHttpContextAccessor http,
    OperationContext ops,
    IChangeLog? log = null,
    MemberLimits? limits = null
)
{
    private Guid UserId => user.UserId;

    public async Task<PlanningDbContext> Open(CancellationToken ct) => await factory.CreateDbContextAsync(ct);

    internal static ApiErrorException Missing() => new("calendar_event_missing", 404);

    // ---- lookup ----

    // The primary calendar belongs to the user. A new installation gets one on first use.
    internal async Task<CalendarEntry> PrimaryCalendar(
        PlanningDbContext db,
        bool create,
        CancellationToken ct
    )
    {
        var calendar = await db.Calendars.FirstOrDefaultAsync(
            row => row.UserId == UserId && row.Primary && row.DeletedUtc == null,
            ct
        );
        if (calendar != null || !create)
        {
            return calendar ?? throw Missing();
        }
        var now = clock.GetUtcNow();
        calendar = new CalendarEntry
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            Title = "Calendar",
            Zone = "UTC",
            Primary = true,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = SyncStates.LocalOnly,
        };
        db.Calendars.Add(calendar);
        await Save(db, ct);
        return calendar;
    }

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
    );

    internal async Task<Target> Resolve(PlanningDbContext db, string id, bool tracked, CancellationToken ct)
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
        row ??= await Mine(db, tracked).FirstOrDefaultAsync(item => item.GoogleId == id, ct);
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

    // ---- mapping ----

    internal static string EtagOf(EventEntry? stored, EventEntry? series) =>
        stored != null ? Etags.Of(stored.Version) : "s" + (series?.Version ?? 0);

    internal CalendarEventDto ToDto(EventInstance item, int attachments)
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

    // ---- reads ----

    private static void CheckRange(DateOnly from, DateOnly to)
    {
        if (from == default || to.DayNumber - from.DayNumber is < 1 or > 62)
        {
            throw new ApiErrorException("invalid_calendar_range");
        }
    }

    private async Task<List<EventInstance>> Window(
        PlanningDbContext db,
        DateOnly from,
        DateOnly to,
        string zoneId,
        CancellationToken ct
    )
    {
        CheckRange(from, to);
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
            throw new ApiErrorException("invalid_calendar_range");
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
            throw new ApiErrorException("invalid_calendar_range");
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

    public async Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct)
    {
        await using var db = await Open(ct);
        var items = await Window(db, from, to, zone, ct);
        var files = await AttachmentCounts(db, items, ct);
        return new(
            true,
            items
                .Select(item => ToDto(item, files.GetValueOrDefault(item.Series?.Id ?? item.Row.Id)))
                .ToArray()
        );
    }

    public async Task<CalendarQueryPageDto> Search(CalendarQueryDto filter, CancellationToken ct)
    {
        if (filter.Offset < 0 || filter.Limit is < 1 or > 100)
        {
            throw new ApiErrorException("invalid_page");
        }
        if (filter.Search is { Length: > PlanningText.MaxSearch })
        {
            throw GoogleTaskFilter.Invalid("search", $"Use at most {PlanningText.MaxSearch} characters.");
        }
        await using var db = await Open(ct);
        var items = await Window(db, filter.From, filter.To, filter.Zone, ct);
        var search = string.IsNullOrWhiteSpace(filter.Search)
            ? null
            : PlanningText.Fold(filter.Search.Trim());
        var rows = items
            .Where(item =>
                search == null
                || PlanningText.Matches(search, item.Row.Title, item.Row.Description, item.Row.Location)
            )
            .ToArray();
        var page = rows.Skip(filter.Offset).Take(filter.Limit + 1).ToArray();
        var visible = page.Take(filter.Limit).ToArray();
        var files = await AttachmentCounts(db, visible, ct);
        return new(
            true,
            visible
                .Select(item => ToDto(item, files.GetValueOrDefault(item.Series?.Id ?? item.Row.Id)))
                .ToArray(),
            page.Length > filter.Limit,
            rows.Length
        );
    }

    public async Task<CalendarEventDto> Get(string id, CancellationToken ct)
    {
        await using var db = await Open(ct);
        var target = await Resolve(db, id, false, ct);
        var item = Instance(target);
        var files = await AttachmentCounts(db, [item], ct);
        return ToDto(item, files.GetValueOrDefault(item.Series?.Id ?? item.Row.Id));
    }

    private static EventInstance Instance(Target target)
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

    public async Task<CalendarChangePageDto> Changes(DateTimeOffset since, CancellationToken ct)
    {
        await using var db = await Open(ct);
        var rows = await db
            .Events.AsNoTracking()
            .Where(row => row.UserId == UserId && row.UpdatedUtc >= since)
            .OrderBy(row => row.UpdatedUtc)
            .ThenBy(row => row.Id)
            .Take(EventRules.MaxEvents + 1)
            .ToArrayAsync(ct);
        if (rows.Length > EventRules.MaxEvents)
        {
            throw new ApiErrorException("invalid_calendar_range");
        }
        return new(
            true,
            rows.Select(row => new CalendarChangeDto(
                    row.SeriesId != null
                        ? EventRules.OccurrenceId(
                            row.SeriesId.Value,
                            row.OriginalStartUtc,
                            row.OriginalStartDate
                        )
                        : row.Id.ToString("N"),
                    row.Title,
                    row.DeletedUtc != null || row.Cancelled,
                    row.CreatedUtc,
                    row.UpdatedUtc
                ))
                .ToArray()
        );
    }

    internal static string Snapshot(EventEntry row) => JsonSerializer.Serialize(row, PlanningJson.Options);
}
