using System.Globalization;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;

namespace DayByDay.Planning.Business.TaskItem.Google;

// Keep the owner's change history limited to planner fields. Provider metadata stays out.
internal static class GoogleChanges
{
    public static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;

    public static string? Date(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string? Status(bool? completed) =>
        completed switch
        {
            true => "Completed",
            false => "Open",
            _ => null,
        };

    private static string? Instant(DateTimeOffset? time) =>
        time?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF' UTC'", CultureInfo.InvariantCulture);

    public static FieldChange[] Event(
        GoogleEvent current,
        CalendarUpdateRequestDto? edit = null,
        bool includeSchedule = true
    )
    {
        var changes = new List<FieldChange>
        {
            new("Title", Text(current.Summary), Text(edit?.Title)),
            new("Description", Text(current.Description), Text(edit?.Description)),
        };
        if (includeSchedule)
        {
            var endDate = edit?.EndDate ?? edit?.DueDate?.AddDays(1);
            var zone = edit?.StartUtc == null ? null : edit.Zone;
            changes.Add(new("Start date", Date(current.Start?.Date), Date(edit?.DueDate)));
            changes.Add(new("End date (exclusive)", Date(current.End?.Date), Date(endDate)));
            changes.Add(new("Start time", Instant(current.Start?.DateTime), Instant(edit?.StartUtc)));
            changes.Add(new("End time", Instant(current.End?.DateTime), Instant(edit?.EndUtc)));
            changes.Add(new("Start time zone", current.Start?.TimeZone, zone));
            changes.Add(new("End time zone", current.End?.TimeZone, zone));
        }

        // Unspecified options survive an update. A deletion removes all saved fields.
        if (edit == null || edit.Location != null)
        {
            changes.Add(new("Location", Text(current.Location), Text(edit?.Location)));
        }
        if (edit == null || edit.Visibility != null)
        {
            changes.Add(new("Visibility", current.Visibility ?? "default", edit?.Visibility));
        }
        if (edit == null || edit.Transparency != null)
        {
            changes.Add(
                new(
                    "Availability",
                    Availability(current.Transparency ?? "opaque"),
                    Availability(edit?.Transparency)
                )
            );
        }
        if (edit == null || edit.ColorId != null)
        {
            changes.Add(new("Colour", Colour(current.ColorId), edit == null ? null : Colour(edit.ColorId)));
        }
        if (edit == null || edit.ReminderMode != null)
        {
            changes.Add(
                new(
                    "Reminders",
                    Reminders(current.Reminders?.Mode ?? "default", current.Reminders?.Overrides),
                    Reminders(edit?.ReminderMode, edit?.Reminders)
                )
            );
        }
        if (edit == null)
        {
            changes.Add(new("Status", Status(current.Completed), null));
        }
        return changes.ToArray();
    }

    private static string? Availability(string? value) =>
        value switch
        {
            "opaque" => "Busy",
            "transparent" => "Free",
            _ => null,
        };

    private static string Colour(string? id) =>
        id switch
        {
            "1" => "Lavender",
            "2" => "Sage",
            "3" => "Grape",
            "4" => "Flamingo",
            "5" => "Banana",
            "6" => "Tangerine",
            "7" => "Peacock",
            "8" => "Graphite",
            "9" => "Blueberry",
            "10" => "Basil",
            "11" => "Tomato",
            _ => "Calendar default",
        };

    private static string? Reminders(string? mode, CalendarReminderDto[]? reminders) =>
        mode switch
        {
            "default" => "Calendar default",
            "none" => "None",
            "custom" when reminders != null => string.Join(
                ", ",
                reminders
                    .OfType<CalendarReminderDto>()
                    .Select(item =>
                        $"{(item.Method == "email" ? "Email" : "Pop-up")} {item.Minutes} min before"
                    )
            ),
            _ => null,
        };
}
