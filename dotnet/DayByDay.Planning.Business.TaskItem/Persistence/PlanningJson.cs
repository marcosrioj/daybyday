using System.Text.Json;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// JSON stored in jsonb columns and in history snapshots. Web defaults keep the names stable and readable.
internal static class PlanningJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Read<T>(string? json, T fallback)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return fallback;
        }
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? fallback;
        }
        catch (JsonException)
        {
            return fallback;
        }
    }

    public static TaskReminderDto[] TaskReminders(string json) => Read(json, Array.Empty<TaskReminderDto>());

    public static CalendarReminderDto[] EventReminders(string json) =>
        Read(json, Array.Empty<CalendarReminderDto>());

    public static CalendarAttendeeDto[] Attendees(string json) =>
        Read(json, Array.Empty<CalendarAttendeeDto>());

    public static GoogleTaskLinkDto[] Links(string json) => Read(json, Array.Empty<GoogleTaskLinkDto>());
}
