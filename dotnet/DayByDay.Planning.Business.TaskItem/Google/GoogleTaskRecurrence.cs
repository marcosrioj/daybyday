using System.Globalization;
using System.Text.Json;

namespace DayByDay.Planning.Business.TaskItem.Google;

// A date calculated from a rule is only a candidate. It does not establish a Google task.
internal sealed record GoogleTaskRecurrence(
    GoogleTaskRecurrence.Empty? DailySchedule,
    GoogleTaskRecurrence.Weekly? WeeklySchedule,
    GoogleTaskRecurrence.Monthly? MonthlySchedule,
    GoogleTaskRecurrence.Empty? YearlySchedule,
    int? Interval,
    int? CountLimit,
    DateOnly? EndDate
)
{
    internal sealed record Empty;

    internal sealed record Weekly(string[]? DaysOfWeek);

    internal sealed record Monthly(int? DayOfMonth, RelativeDay? MonthlyDayOfWeek);

    internal sealed record RelativeDay(int WeekNumber, string DayOfWeek);

    // Weekly days are an unordered list. Record equality alone compares the array references.
    public bool SameSchedule(GoogleTaskRecurrence other) =>
        (Interval ?? 1) == (other.Interval ?? 1)
        && CountLimit == other.CountLimit
        && EndDate == other.EndDate
        && DailySchedule == other.DailySchedule
        && MonthlySchedule == other.MonthlySchedule
        && YearlySchedule == other.YearlySchedule
        && (
            WeeklySchedule == null && other.WeeklySchedule == null
            || WeeklySchedule?.DaysOfWeek is { Length: > 0 and <= 7 } days
                && other.WeeklySchedule?.DaysOfWeek is { Length: > 0 and <= 7 } next
                && days.Order(StringComparer.Ordinal).SequenceEqual(next.Order(StringComparer.Ordinal))
        );

    public DateOnly? NextDate(DateOnly current)
    {
        var interval = Interval ?? 1;
        if (
            current == default
            || interval < 1
            || CountLimit is <= 1
            || CountLimit != null && EndDate != null
            || EndDate <= current
        )
        {
            return null;
        }
        var next = (DailySchedule, WeeklySchedule, MonthlySchedule, YearlySchedule) switch
        {
            (not null, null, null, null) => AddDays(current, interval),
            (null, { DaysOfWeek: { Length: > 0 and <= 7 } days }, null, null) => NextWeekday(
                current,
                days,
                interval
            ),
            (null, null, { } monthly, null) => NextMonth(current, monthly, interval),
            (null, null, null, not null) => NextMonth(current, new(current.Day, null), 12L * interval),
            _ => null,
        };
        return next > EndDate ? null : next;
    }

    private static DateOnly? AddDays(DateOnly current, long days) =>
        days <= DateOnly.MaxValue.DayNumber - current.DayNumber ? current.AddDays((int)days) : null;

    private static DateOnly? NextWeekday(DateOnly current, string[] days, int interval)
    {
        // Keep later days of this Monday-based week before advancing by the repeat interval.
        var today = ((int)current.DayOfWeek + 6) % 7;
        var indexes = new HashSet<int>();
        foreach (var day in days)
        {
            if (ParseWeekday(day) is not { } weekday || !indexes.Add(((int)weekday + 6) % 7))
            {
                return null;
            }
        }
        if (!indexes.Contains(today))
        {
            return null;
        }
        var distance = indexes.Min(day => day > today ? day - today : 7L * interval + day - today);
        return AddDays(current, distance);
    }

    private static DateOnly? NextMonth(DateOnly current, Monthly rule, long interval)
    {
        var first = new DateOnly(current.Year, current.Month, 1);
        if (DayInMonth(first, rule) != current.Day)
        {
            return null;
        }
        // Advance from day one so a missing day (including 29 February) never changes the rule.
        while (interval <= (9999 - first.Year) * 12 + 12 - first.Month)
        {
            first = first.AddMonths((int)interval);
            if (DayInMonth(first, rule) is { } day)
            {
                return first.AddDays(day - 1);
            }
        }
        return null;
    }

    private static int? DayInMonth(DateOnly first, Monthly rule)
    {
        var last = DateTime.DaysInMonth(first.Year, first.Month);
        if (rule.MonthlyDayOfWeek is not { } relative)
        {
            return rule.DayOfMonth switch
            {
                -1 => last,
                >= 1 when rule.DayOfMonth <= last => rule.DayOfMonth,
                _ => null,
            };
        }
        if (rule.DayOfMonth != null || ParseWeekday(relative.DayOfWeek) is not { } weekday)
        {
            return null;
        }
        var offset = (weekday - first.DayOfWeek + 7) % 7;
        return relative.WeekNumber switch
        {
            -1 => last - (last - 1 - offset) % 7,
            >= 1 and <= 4 => 1 + offset + 7 * (relative.WeekNumber - 1),
            _ => null,
        };
    }

    public string? Describe(DateOnly scheduledDate)
    {
        var unit = (DailySchedule, WeeklySchedule, MonthlySchedule, YearlySchedule) switch
        {
            (not null, null, null, null) => "day",
            (null, not null, null, null) => "week",
            (null, null, not null, null) => "month",
            (null, null, null, not null) => "year",
            _ => null,
        };
        if (unit == null || Interval is <= 0)
        {
            return null;
        }

        var text = Interval is > 1 ? $"Every {Interval} {unit}s" : $"Every {unit}";
        if (WeeklySchedule?.DaysOfWeek is { Length: > 0 and <= 7 } days)
        {
            text += " on " + string.Join(", ", days.Select(Weekday));
        }
        if (MonthlySchedule != null)
        {
            text += MonthlySchedule switch
            {
                { DayOfMonth: -1 } => " on the last day",
                { DayOfMonth: >= 1 and <= 31 } => $" on day {MonthlySchedule.DayOfMonth}",
                { MonthlyDayOfWeek: { } day } =>
                    $" on the {Ordinal(day.WeekNumber)} {Weekday(day.DayOfWeek)}",
                _ => throw new JsonException(),
            };
        }
        if (YearlySchedule != null)
        {
            text += " on " + scheduledDate.ToString("MMMM d", CultureInfo.InvariantCulture);
        }
        if (EndDate is { } end)
        {
            return text + " until " + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        return CountLimit is > 0 ? text + $" · {CountLimit} occurrence" + (CountLimit == 1 ? "" : "s") : text;
    }

    // The same rule as local text, so an imported repeating task keeps its schedule.
    public string? ToRule()
    {
        var code = (DailySchedule, WeeklySchedule, MonthlySchedule, YearlySchedule) switch
        {
            (not null, null, null, null) => "DAILY",
            (null, not null, null, null) => "WEEKLY",
            (null, null, not null, null) => "MONTHLY",
            (null, null, null, not null) => "YEARLY",
            _ => null,
        };
        if (code == null || CountLimit != null && EndDate != null)
        {
            return null;
        }
        var parts = new List<string> { "FREQ=" + code };
        if (Interval is > 1)
        {
            parts.Add("INTERVAL=" + Interval.Value.ToString(CultureInfo.InvariantCulture));
        }
        if (WeeklySchedule?.DaysOfWeek is { Length: > 0 and <= 7 } days)
        {
            var codes = days.Select(day => ParseWeekday(day) is { } weekday ? Code(weekday) : null).ToArray();
            if (codes.Any(item => item == null))
            {
                return null;
            }
            parts.Add("BYDAY=" + string.Join(",", codes));
        }
        if (MonthlySchedule is { } monthly)
        {
            if (monthly.DayOfMonth is { } day and (-1 or (>= 1 and <= 31)))
            {
                parts.Add("BYMONTHDAY=" + day.ToString(CultureInfo.InvariantCulture));
            }
            else if (
                monthly.MonthlyDayOfWeek is { } relative
                && ParseWeekday(relative.DayOfWeek) is { } weekday
            )
            {
                parts.Add(
                    $"BYDAY={relative.WeekNumber.ToString(CultureInfo.InvariantCulture)}{Code(weekday)}"
                );
            }
            else
            {
                return null;
            }
        }
        if (CountLimit is > 0)
        {
            parts.Add("COUNT=" + CountLimit.Value.ToString(CultureInfo.InvariantCulture));
        }
        if (EndDate is { } end)
        {
            parts.Add("UNTIL=" + end.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        }
        return "RRULE:" + string.Join(";", parts);
    }

    private static string Code(DayOfWeek day) => day.ToString()[..2].ToUpperInvariant();

    private static string Weekday(string day) => ParseWeekday(day)?.ToString() ?? throw new JsonException();

    private static DayOfWeek? ParseWeekday(string day) =>
        day switch
        {
            "MONDAY" => DayOfWeek.Monday,
            "TUESDAY" => DayOfWeek.Tuesday,
            "WEDNESDAY" => DayOfWeek.Wednesday,
            "THURSDAY" => DayOfWeek.Thursday,
            "FRIDAY" => DayOfWeek.Friday,
            "SATURDAY" => DayOfWeek.Saturday,
            "SUNDAY" => DayOfWeek.Sunday,
            _ => null,
        };

    private static string Ordinal(int week) =>
        week switch
        {
            1 => "first",
            2 => "second",
            3 => "third",
            4 => "fourth",
            -1 => "last",
            _ => throw new JsonException(),
        };
}
