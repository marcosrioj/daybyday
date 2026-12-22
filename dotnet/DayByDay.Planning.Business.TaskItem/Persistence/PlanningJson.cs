using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// JSON stored in jsonb columns and in history snapshots. Web defaults keep the names stable and readable. Whose record it
// is stands in the row's own column and is left out here, so a backup of the history opens under any user ID.
internal static class PlanningJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { OmitUser } },
    };

    private static void OmitUser(JsonTypeInfo type)
    {
        foreach (var property in type.Properties.Where(property => property.Name == "userId"))
        {
            property.ShouldSerialize = static (_, _) => false;
        }
    }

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

    public static TaskLinkDto[] Links(string json) => Read(json, Array.Empty<TaskLinkDto>());
}
