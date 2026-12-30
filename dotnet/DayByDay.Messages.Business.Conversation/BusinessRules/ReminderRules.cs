using DayByDay.Messages.Business.Conversation.Items;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// When the next reminder of an item goes out. The record gives the time each time this is asked, so an edit moves it.
internal static class ReminderRules
{
    // A reminder at an exact instant, or a snoozed one without a start, still helps for this long.
    public static readonly TimeSpan Useful = TimeSpan.FromHours(12);

    public const string NoTime = "no_time";
    public const string Completed = "completed";
    public const string Announced = "announced";
    public const string Past = "past";
    public const string Quiet = "quiet_hours";

    // How the user wants their reminders on one channel. DayMinute stands for the time of a date without one.
    public sealed record Settings(int Lead, int DayMinute, int QuietFrom, int QuietTo, TimeZoneInfo Zone)
    {
        // One reminder can have a time of its own.
        public Settings Before(int? lead) => this with { Lead = lead ?? Lead };
    }

    // About is the instant that the reminder announces, so that each one is announced once. Reason says why there is none.
    public sealed record Plan(
        DateTimeOffset? DueUtc,
        DateTimeOffset? AboutUtc,
        DateTimeOffset? ExpiresUtc,
        string? Reason
    );

    // Since is when the person asked for the reminder, or agreed to reminders again. What was already over by then is not
    // announced.
    public static Plan Next(
        PlannerItem item,
        Settings settings,
        DateTimeOffset since,
        DateTimeOffset? announced,
        DateTimeOffset? snoozed,
        DateTimeOffset now
    )
    {
        if (item.Completed)
        {
            return None(Completed);
        }
        if (snoozed is { } later && later > since)
        {
            // It is the same reminder again. The record does not move.
            var end = item.StartUtc is { } begins ? begins : later + Useful;
            return Fit(later, announced ?? later, end, settings, now);
        }
        foreach (var (about, due, end) in Moments(item, settings))
        {
            // A task can have several instants, and one that is before the last announced one is over. An event or a date
            // has one, so another instant means that it moved.
            var known = item.ReminderUtc.Length > 0 ? about <= announced : about == announced;
            if (!known && about > since && end > now)
            {
                return Fit(due, about, end, settings, now);
            }
        }
        return None(
            !HasTime(item) ? NoTime
            : announced != null ? Announced
            : Past
        );
    }

    public static bool HasTime(PlannerItem item) =>
        item.StartUtc != null || item.Date != null || item.ReminderUtc.Length > 0;

    // The instants a reminder can announce, in order: those that the task has, else the start or the date less the lead.
    private static IEnumerable<(DateTimeOffset About, DateTimeOffset Due, DateTimeOffset End)> Moments(
        PlannerItem item,
        Settings settings
    )
    {
        if (item.ReminderUtc.Length > 0)
        {
            foreach (var instant in item.ReminderUtc.Order())
            {
                yield return (instant, instant, instant + Useful);
            }
        }
        else if (item.StartUtc is { } start)
        {
            yield return (start, start.AddMinutes(-settings.Lead), start);
        }
        else if (item.Date is { } date)
        {
            var time = QuietRules.At(date, settings.DayMinute, settings.Zone);
            var midnight = QuietRules.At(date.AddDays(1), 0, settings.Zone);
            yield return (time, time.AddMinutes(-settings.Lead), midnight);
        }
    }

    // Out of the quiet hours: after them when that is still in time, else before them, else not at all.
    private static Plan Fit(
        DateTimeOffset due,
        DateTimeOffset about,
        DateTimeOffset end,
        Settings settings,
        DateTimeOffset now
    )
    {
        var at = due < now ? now : due;
        if (QuietRules.End(at, settings.QuietFrom, settings.QuietTo, settings.Zone) is not { } quietEnd)
        {
            return at < end ? new(at, about, end, null) : None(Past);
        }
        if (quietEnd < end)
        {
            return new(quietEnd, about, end, null);
        }
        var before = QuietRules.LastBefore(at, settings.QuietFrom, settings.QuietTo, settings.Zone);
        return before >= now ? new(before, about, end, null) : None(Quiet);
    }

    private static Plan None(string reason) => new(null, null, null, reason);
}
