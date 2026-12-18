using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal sealed record GoogleEventSettings(
    string? Location,
    string? Visibility,
    string? Transparency,
    string? ColorId,
    string? ReminderMode,
    CalendarReminderDto[]? Reminders
)
{
    private static readonly string[] Colours =
    [
        "default",
        "1",
        "2",
        "3",
        "4",
        "5",
        "6",
        "7",
        "8",
        "9",
        "10",
        "11",
    ];

    internal void Apply(JsonObject body)
    {
        if (
            Location is { Length: > 1024 }
            || Visibility is not (null or "default" or "public" or "private" or "confidential")
            || Transparency is not (null or "opaque" or "transparent")
            || (ColorId != null && !Colours.Contains(ColorId))
            || ReminderMode is not (null or "default" or "none" or "custom")
            || (ReminderMode != "custom" && Reminders is { Length: > 0 })
        )
        {
            throw Invalid();
        }

        // Omitted settings must survive a PATCH from the simple editor or an older client.
        if (Location != null)
        {
            body["location"] = Location;
        }
        if (Visibility != null)
        {
            body["visibility"] = Visibility;
        }
        if (Transparency != null)
        {
            body["transparency"] = Transparency;
        }
        if (ColorId != null)
        {
            body["colorId"] = ColorId == "default" ? null : ColorId;
        }
        if (ReminderMode != null)
        {
            body["reminders"] = new JsonObject
            {
                ["useDefault"] = ReminderMode == "default",
                ["overrides"] = ReminderMode == "custom" ? Overrides() : new JsonArray(),
            };
        }
    }

    private JsonArray Overrides()
    {
        if (Reminders is not { Length: >= 1 and <= 5 })
        {
            throw Invalid();
        }
        var overrides = new JsonArray();
        foreach (var reminder in Reminders)
        {
            if (reminder is not { Method: "email" or "popup", Minutes: >= 0 and <= 40320 })
            {
                throw Invalid();
            }
            overrides.Add(new JsonObject { ["method"] = reminder.Method, ["minutes"] = reminder.Minutes });
        }
        return overrides;
    }

    private static ApiErrorException Invalid() => new("invalid_calendar_event");
}
