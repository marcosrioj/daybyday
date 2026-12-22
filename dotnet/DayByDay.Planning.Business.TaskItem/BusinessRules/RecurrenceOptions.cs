using System.Globalization;
using DayByDay.Models.Planning.Dtos.Calendar;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

internal static class RecurrenceOptions
{
    private static readonly string[] Weekdays = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    // Accept a small set of typed options. Never concatenate raw RRULE input.
    internal static string? Rule(CalendarCreateRequestDto draft, TimeZoneInfo zone)
    {
        var days = draft.RecurrenceDays ?? [];
        var interval = draft.RecurrenceInterval ?? 1;
        if (draft.Recurrence == "none")
        {
            if (
                interval != 1
                || days.Length != 0
                || draft.RecurrenceCount != null
                || draft.RecurrenceUntil != null
            )
            {
                throw EventRules.Invalid(
                    "recurrence",
                    "Use daily, weekly, monthly or yearly with the other recurrence fields."
                );
            }
            return null;
        }

        if (draft.Recurrence is not ("daily" or "weekly" or "monthly" or "yearly"))
        {
            throw EventRules.Invalid("recurrence", "Use none, daily, weekly, monthly or yearly.");
        }
        if (interval is < 1 or > 99)
        {
            throw EventRules.Invalid("recurrenceInterval", "Use 1 to 99.");
        }
        if (draft.RecurrenceCount is < 2 or > 999)
        {
            throw EventRules.Invalid("recurrenceCount", "Use 2 to 999.");
        }
        if (draft.RecurrenceCount != null && draft.RecurrenceUntil != null)
        {
            throw EventRules.Invalid("recurrenceUntil", "Use recurrenceCount or recurrenceUntil, not both.");
        }

        // The schedule has already been checked for exactly one of dueDate and startUtc.
        var first = draft.DueDate
            ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(draft.StartUtc!.Value, zone).Date);
        var rule = "RRULE:FREQ=" + draft.Recurrence.ToUpperInvariant();
        if (interval > 1)
        {
            rule += ";INTERVAL=" + interval.ToString(CultureInfo.InvariantCulture);
        }
        if (days.Length > 0)
        {
            if (
                draft.Recurrence != "weekly"
                || days.Length > 7
                || days.Any(day => !Weekdays.Contains(day))
                || days.Distinct(StringComparer.Ordinal).Count() != days.Length
                || !days.Contains(Weekdays[(int)first.DayOfWeek])
            )
            {
                throw EventRules.Invalid(
                    "recurrenceDays",
                    "Use MO to SU once each with weekly, and include the weekday of the first date."
                );
            }
            rule += ";BYDAY=" + string.Join(",", days);
        }
        if (draft.RecurrenceCount is { } count)
        {
            rule += ";COUNT=" + count.ToString(CultureInfo.InvariantCulture);
        }
        if (draft.RecurrenceUntil is { } until)
        {
            if (until < first || (draft.DueDate == null && until == DateOnly.MaxValue))
            {
                throw EventRules.Invalid("recurrenceUntil", "Use a date on or after the first one.");
            }
            rule +=
                ";UNTIL="
                + (
                    draft.DueDate != null
                        ? until.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                        : EndOfDayUtc(until, zone)
                );
        }
        return rule;
    }

    private static string EndOfDayUtc(DateOnly day, TimeZoneInfo zone)
    {
        // UNTIL is inclusive. Calculate the UTC boundary using the final day's offset, not the first day's.
        var end = day.ToDateTime(new TimeOnly(23, 59, 59));
        while (zone.IsInvalidTime(end))
        {
            end = end.AddMinutes(-1);
        }
        var offset = zone.IsAmbiguousTime(end)
            ? zone.GetAmbiguousTimeOffsets(end).Min()
            : zone.GetUtcOffset(end);
        var utc = end.Subtract(offset);
        return utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
    }
}
