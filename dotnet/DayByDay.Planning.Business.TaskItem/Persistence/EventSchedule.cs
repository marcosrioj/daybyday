using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.Entities;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// One concrete occurrence: a stored event, or a date of a series with any exception applied.
internal sealed record EventInstance(
    EventEntry Row,
    EventEntry? Series,
    string Id,
    string Etag,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? StartDate,
    DateOnly? EndDate
);

// Expands a series into the occurrences inside a window. Local wall-clock times follow the series zone,
// so a 09:00 meeting stays at 09:00 across a daylight saving change.
internal static class EventSchedule
{
    public static IEnumerable<(
        DateTimeOffset? StartUtc,
        DateTimeOffset? EndUtc,
        DateOnly? StartDate,
        DateOnly? EndDate
    )> Expand(
        EventEntry master,
        DateTimeOffset windowStart,
        DateTimeOffset windowEnd,
        DateOnly windowFirstDay,
        DateOnly windowLastDay
    )
    {
        if (RecurrenceRule.TryParse(master.RecurrenceRule) is not { } rule)
        {
            yield break;
        }
        if (master.StartDate is { } firstDay && master.EndDate is { } endDay)
        {
            var span = endDay.DayNumber - firstDay.DayNumber;
            foreach (
                var date in rule.Dates(firstDay, windowFirstDay.AddDays(-span), windowLastDay.AddDays(1))
            )
            {
                if (UntilUtc(rule, date) is false)
                {
                    yield break;
                }
                if (date.AddDays(span) > windowFirstDay && date <= windowLastDay)
                {
                    yield return (null, null, date, date.AddDays(span));
                }
            }
            yield break;
        }
        var zone = EventRules.Zone(master.Zone ?? "UTC");
        var start = TimeZoneInfo.ConvertTime(master.StartUtc!.Value, zone);
        var first = DateOnly.FromDateTime(start.DateTime);
        var time = TimeOnly.FromDateTime(start.DateTime);
        var length = master.EndUtc!.Value - master.StartUtc.Value;
        var from = DateOnly.FromDateTime(windowStart.UtcDateTime).AddDays(-2);
        var to = DateOnly.FromDateTime(windowEnd.UtcDateTime).AddDays(2);
        foreach (var date in rule.Dates(first, from, to))
        {
            var begin = EventRules.ToUtc(date, time, zone);
            if (rule.UntilUtc is { } until && begin > until)
            {
                yield break;
            }
            var finish = begin + length;
            if (
                begin < windowEnd
                && (finish > windowStart || (length == TimeSpan.Zero && begin >= windowStart))
            )
            {
                yield return (begin, finish, null, null);
            }
        }
    }

    // Used for all-day series, whose UNTIL is a date. Null when no bound applies.
    private static bool? UntilUtc(RecurrenceRule rule, DateOnly date) =>
        rule.UntilDate is { } until ? date <= until : null;
}
