using System.Globalization;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// The subset of RFC 5545 that DayByDay edits: DAILY, WEEKLY, MONTHLY and YEARLY with INTERVAL, COUNT, UNTIL,
// BYDAY (with an ordinal for monthly rules), BYMONTHDAY and BYMONTH. Anything else is rejected, never guessed.
internal sealed record RecurrenceRule(
    string Frequency,
    int Interval,
    int? Count,
    DateOnly? UntilDate,
    DateTimeOffset? UntilUtc,
    (int Ordinal, DayOfWeek Day)[] ByDay,
    int[] ByMonthDay,
    int[] ByMonth
)
{
    public const int MaxSteps = 20_000;
    private static readonly string[] Weekdays = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    public static RecurrenceRule? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 512)
        {
            return null;
        }
        var body = text.Trim();
        if (body.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase))
        {
            body = body[6..];
        }
        string? frequency = null;
        var interval = 1;
        int? count = null;
        DateOnly? untilDate = null;
        DateTimeOffset? untilUtc = null;
        var byDay = new List<(int, DayOfWeek)>();
        var byMonthDay = new List<int>();
        var byMonth = new List<int>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in body.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length != 2 || !seen.Add(pair[0].ToUpperInvariant()))
            {
                return null;
            }
            var value = pair[1];
            switch (pair[0].ToUpperInvariant())
            {
                case "FREQ":
                    if (value.ToUpperInvariant() is not ("DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY"))
                    {
                        return null;
                    }
                    frequency = value.ToUpperInvariant();
                    break;
                case "INTERVAL":
                    if (!Number(value, out interval) || interval is < 1 or > 999)
                    {
                        return null;
                    }
                    break;
                case "COUNT":
                    if (!Number(value, out var parsedCount) || parsedCount is < 1 or > 9999)
                    {
                        return null;
                    }
                    count = parsedCount;
                    break;
                case "UNTIL":
                    if (
                        value.Length == 8
                        && DateOnly.TryParseExact(
                            value,
                            "yyyyMMdd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var day
                        )
                    )
                    {
                        untilDate = day;
                    }
                    else if (
                        DateTimeOffset.TryParseExact(
                            value,
                            "yyyyMMdd'T'HHmmss'Z'",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal,
                            out var instant
                        )
                    )
                    {
                        untilUtc = instant;
                    }
                    else
                    {
                        return null;
                    }
                    break;
                case "BYDAY":
                    foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (token.Length < 2 || token.Length > 4)
                        {
                            return null;
                        }
                        var code = token[^2..].ToUpperInvariant();
                        var index = Array.IndexOf(Weekdays, code);
                        var prefix = token[..^2];
                        var ordinal = 0;
                        if (
                            index < 0
                            || (
                                prefix.Length > 0
                                && (!Number(prefix, out ordinal) || ordinal is 0 or < -5 or > 5)
                            )
                        )
                        {
                            return null;
                        }
                        byDay.Add((ordinal, (DayOfWeek)index));
                    }
                    break;
                case "BYMONTHDAY":
                    foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!Number(token, out var monthDay) || monthDay is 0 or < -31 or > 31)
                        {
                            return null;
                        }
                        byMonthDay.Add(monthDay);
                    }
                    break;
                case "BYMONTH":
                    foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!Number(token, out var month) || month is < 1 or > 12)
                        {
                            return null;
                        }
                        byMonth.Add(month);
                    }
                    break;
                case "WKST":
                    if (Array.IndexOf(Weekdays, value.ToUpperInvariant()) < 0)
                    {
                        return null;
                    }
                    break;
                default:
                    return null;
            }
        }
        if (frequency == null || (count != null && (untilDate != null || untilUtc != null)))
        {
            return null;
        }
        // Ordinals only make sense for monthly and yearly rules.
        if (byDay.Any(item => item.Item1 != 0) && frequency is "DAILY" or "WEEKLY")
        {
            return null;
        }
        return new(
            frequency,
            interval,
            count,
            untilDate,
            untilUtc,
            byDay.ToArray(),
            byMonthDay.ToArray(),
            byMonth.ToArray()
        );
    }

    // The rule written again from its parts, so what is sent to a provider never carries text that was not parsed.
    public string ToRrule()
    {
        var parts = new List<string> { "FREQ=" + Frequency };
        if (Interval > 1)
        {
            parts.Add("INTERVAL=" + Interval.ToString(CultureInfo.InvariantCulture));
        }
        if (Count is { } count)
        {
            parts.Add("COUNT=" + count.ToString(CultureInfo.InvariantCulture));
        }
        if (UntilDate is { } day)
        {
            parts.Add("UNTIL=" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        }
        else if (UntilUtc is { } instant)
        {
            parts.Add(
                "UNTIL=" + instant.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)
            );
        }
        if (ByDay.Length > 0)
        {
            parts.Add(
                "BYDAY="
                    + string.Join(
                        ",",
                        ByDay.Select(item =>
                            (item.Ordinal == 0 ? "" : item.Ordinal.ToString(CultureInfo.InvariantCulture))
                            + Weekdays[(int)item.Day]
                        )
                    )
            );
        }
        if (ByMonthDay.Length > 0)
        {
            parts.Add(
                "BYMONTHDAY="
                    + string.Join(",", ByMonthDay.Select(item => item.ToString(CultureInfo.InvariantCulture)))
            );
        }
        if (ByMonth.Length > 0)
        {
            parts.Add(
                "BYMONTH="
                    + string.Join(",", ByMonth.Select(item => item.ToString(CultureInfo.InvariantCulture)))
            );
        }
        return "RRULE:" + string.Join(";", parts);
    }

    private static bool Number(string text, out int value) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    // Local dates of the series from first on, inside [from, to). COUNT counts from the first date.
    // The walk stops at the end of the window, at UNTIL or after MaxSteps periods.
    public IEnumerable<DateOnly> Dates(DateOnly first, DateOnly from, DateOnly to)
    {
        var produced = 0;
        for (var step = 0; step < MaxSteps; step++)
        {
            var periodStart = PeriodStart(first, step);
            if (periodStart >= to && periodStart > first)
            {
                yield break;
            }
            foreach (var date in Period(first, step).Where(date => date >= first).Order())
            {
                if (UntilDate is { } until && date > until)
                {
                    yield break;
                }
                if (date >= to)
                {
                    yield break;
                }
                produced++;
                if (Count is { } limit && produced > limit)
                {
                    yield break;
                }
                if (date >= from)
                {
                    yield return date;
                }
            }
            if (Count is { } total && produced >= total)
            {
                yield break;
            }
        }
    }

    private DateOnly PeriodStart(DateOnly first, int step) =>
        Frequency switch
        {
            "DAILY" => first.AddDays(step * Interval),
            "WEEKLY" => first.AddDays(-DaysFromMonday(first) + step * Interval * 7),
            "MONTHLY" => new DateOnly(first.Year, first.Month, 1).AddMonths(step * Interval),
            _ => new DateOnly(first.Year, 1, 1).AddYears(step * Interval),
        };

    private static int DaysFromMonday(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    private IEnumerable<DateOnly> Period(DateOnly first, int step)
    {
        var start = PeriodStart(first, step);
        switch (Frequency)
        {
            case "DAILY":
                yield return start;
                break;
            case "WEEKLY":
                var days = ByDay.Length > 0 ? ByDay.Select(item => item.Day).ToArray() : [first.DayOfWeek];
                foreach (var day in days.Distinct())
                {
                    yield return start.AddDays(((int)day + 6) % 7);
                }
                break;
            case "MONTHLY":
                foreach (var date in InMonth(first, start.Year, start.Month, true))
                {
                    yield return date;
                }
                break;
            default:
                var months = ByMonth.Length > 0 ? ByMonth : [first.Month];
                foreach (var month in months.Distinct())
                {
                    foreach (
                        var date in InMonth(
                            first,
                            start.Year,
                            month,
                            ByDay.Length > 0 || ByMonthDay.Length > 0
                        )
                    )
                    {
                        yield return date;
                    }
                }
                break;
        }
    }

    private IEnumerable<DateOnly> InMonth(DateOnly first, int year, int month, bool explicitDays)
    {
        var length = DateTime.DaysInMonth(year, month);
        var results = new HashSet<DateOnly>();
        if (ByDay.Length > 0)
        {
            foreach (var (ordinal, day) in ByDay)
            {
                var matches = Enumerable
                    .Range(1, length)
                    .Select(number => new DateOnly(year, month, number))
                    .Where(date => date.DayOfWeek == day)
                    .ToArray();
                if (ordinal == 0)
                {
                    results.UnionWith(matches);
                }
                else
                {
                    var index = ordinal > 0 ? ordinal - 1 : matches.Length + ordinal;
                    if (index >= 0 && index < matches.Length)
                    {
                        results.Add(matches[index]);
                    }
                }
            }
        }
        if (ByMonthDay.Length > 0 || ByDay.Length == 0)
        {
            var numbers = ByMonthDay.Length > 0 ? ByMonthDay : [first.Day];
            foreach (var number in numbers)
            {
                var day = number > 0 ? number : length + number + 1;
                // A day the month lacks (the 31st of April) is skipped, as the rule says.
                if (day >= 1 && day <= length)
                {
                    results.Add(new DateOnly(year, month, day));
                }
            }
        }
        return results;
    }

    // The first date after the given one, or null when the series has ended.
    public DateOnly? Next(DateOnly first, DateOnly after) =>
        Dates(first, after.AddDays(1), DateOnly.MaxValue).Cast<DateOnly?>().FirstOrDefault();
}
