namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// When an event happens: an all-day span with an exclusive end, or a timed span.
internal readonly record struct EventSlot(
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? StartDate,
    DateOnly? EndDate
)
{
    // Exactly one form: an all-day span (dueDate with an exclusive endDate) or a timed span (startUtc before endUtc).
    public static EventSlot Of(DateOnly? day, DateOnly? endDate, DateTimeOffset? start, DateTimeOffset? end)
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
}
