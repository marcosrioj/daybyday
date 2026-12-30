using System.Globalization;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// A time of the day as HH:mm outside and as minutes after midnight inside.
internal static class ClockRules
{
    public static int? Read(string? time) =>
        TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var read)
            ? read.Hour * 60 + read.Minute
            : null;

    public static string Write(int minute) =>
        new TimeOnly(minute / 60, minute % 60).ToString("HH:mm", CultureInfo.InvariantCulture);
}
