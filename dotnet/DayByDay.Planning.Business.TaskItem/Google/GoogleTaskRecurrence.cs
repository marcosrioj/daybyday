using System.Globalization;
using System.Text.Json;

namespace DayByDay.Planning.Business.TaskItem.Google;

// Describe the provider's rule. A rule alone cannot establish another occurrence.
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

    private static string Weekday(string day) =>
        day switch
        {
            "MONDAY" => "Monday",
            "TUESDAY" => "Tuesday",
            "WEDNESDAY" => "Wednesday",
            "THURSDAY" => "Thursday",
            "FRIDAY" => "Friday",
            "SATURDAY" => "Saturday",
            "SUNDAY" => "Sunday",
            _ => throw new JsonException(),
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
