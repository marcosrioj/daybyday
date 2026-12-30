using DayByDay.Planning.Business.TaskItem.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// The hours in which a phone gets no message, as minutes after midnight in a time zone. They may cross midnight. From and
// To are equal when there are none.
internal static class QuietRules
{
    // A participant gets nothing in the evening and the night, whatever the owner chose for their own phone.
    public const int ParticipantFrom = 21 * 60;
    public const int ParticipantTo = 8 * 60;

    // When the quiet hours that hold this instant end, or null when it is not in them.
    public static DateTimeOffset? End(DateTimeOffset instant, int from, int to, TimeZoneInfo zone)
    {
        var (day, minute) = Local(instant, zone);
        if (!Holds(minute, from, to))
        {
            return null;
        }
        return At(minute < to ? day : day.AddDays(1), to, zone);
    }

    // The last minute before the quiet hours that hold this instant began.
    public static DateTimeOffset LastBefore(DateTimeOffset instant, int from, int to, TimeZoneInfo zone)
    {
        var (day, minute) = Local(instant, zone);
        return At(minute >= from ? day : day.AddDays(-1), from, zone).AddMinutes(-1);
    }

    public static bool Holds(int minute, int from, int to) =>
        from < to ? minute >= from && minute < to : from > to && (minute >= from || minute < to);

    // The instant of a minute of the day. It follows daylight-saving time.
    public static DateTimeOffset At(DateOnly day, int minute, TimeZoneInfo zone) =>
        LocalTime.ToUtc(day, new TimeOnly(minute / 60, minute % 60), zone);

    private static (DateOnly Day, int Minute) Local(DateTimeOffset instant, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        return (DateOnly.FromDateTime(local.DateTime), local.Hour * 60 + local.Minute);
    }
}
