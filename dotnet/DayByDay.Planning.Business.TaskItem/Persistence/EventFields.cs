using System.Globalization;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Common.Persistence.Entities;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// The fields of an event that the activity log compares before and after a change.
internal sealed record EventFields(
    string Title,
    string Description,
    string? Start,
    string? End,
    string? Zone,
    string Location,
    string Visibility,
    string Transparency,
    string? Recurrence,
    string? Meeting,
    string? Colour,
    string Reminders,
    string Attendees
)
{
    private static string? Day(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Instant(DateTimeOffset? time) =>
        time?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF' UTC'", CultureInfo.InvariantCulture);

    private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;

    public static EventFields Of(EventEntry row) =>
        new(
            row.Title,
            row.Description,
            Day(row.StartDate) ?? Instant(row.StartUtc),
            Day(row.EndDate) ?? Instant(row.EndUtc),
            row.Zone,
            row.Location,
            row.Visibility,
            row.Transparency,
            row.RecurrenceRule,
            row.MeetingLink,
            row.ColorId,
            row.ReminderMode == "custom"
                ? string.Join(
                    ", ",
                    PlanningJson
                        .EventReminders(row.RemindersJson)
                        .Select(item => $"{item.Method} {item.Minutes} min before")
                )
                : row.ReminderMode,
            row.AttendeesJson
        );

    public FieldChange[] Changes(EventFields? after) =>
        [
            new("Title", Text(Title), Text(after?.Title)),
            new("Description", Text(Description), Text(after?.Description)),
            new("Start", Start, after?.Start),
            new("End (exclusive for all-day)", End, after?.End),
            new("Time zone", Zone, after?.Zone),
            new("Location", Text(Location), Text(after?.Location)),
            new("Visibility", Visibility, after?.Visibility),
            new("Transparency", Transparency, after?.Transparency),
            new("Repeat rule", Recurrence, after?.Recurrence),
            new("Meeting link", Meeting, after?.Meeting),
            new("Colour", Colour, after?.Colour),
            new("Reminders", Reminders, after?.Reminders),
            Guests(after),
        ];

    // The log counts the guests and never keeps their addresses, so it says when only the people are different.
    private FieldChange Guests(EventFields? after)
    {
        static string? Count(string? json) =>
            json != null && PlanningJson.Attendees(json).Length is > 0 and var count
                ? count.ToString(CultureInfo.InvariantCulture)
                : null;
        var before = Count(Attendees);
        var now = Count(after?.Attendees);
        return new(
            "Attendees",
            before,
            now != null && now == before && after!.Attendees != Attendees ? now + " (list changed)" : now
        );
    }
}
