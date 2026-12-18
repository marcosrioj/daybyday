using Cronos;
using DayByDay.Security;

namespace DayByDay.Automation;

public record Routine(Guid Id, int Version, string Kind, string Name, string Cron, string Zone, bool Paused, DateTimeOffset[] NextUtc);
public record Run(Guid Id, Guid RoutineId, DateTimeOffset ScheduledUtc, DateTimeOffset? FinishedUtc, string Status, string Summary);
public record Trigger(string Cron, string Zone);
public record RunRequest(Guid Id, bool Simulate);
public record Schedule(Guid Id, int Version, string Kind, byte[] Name, string Cron, string Zone, bool Paused, DateTimeOffset NextUtc);
internal record Ticket(Guid RoutineId, int Version, string Kind, string Zone, DateTimeOffset At, bool Simulate, bool Late);

public static class Timeline
{
    public static DateTimeOffset[] Preview(string cron, string zone, DateTimeOffset now)
    {
        if (cron.Length > 128 || zone.Length > 128 || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var tz) || (!tz.HasIanaId && zone != "UTC") ||
            !CronExpression.TryParse(cron, out var expression))
            throw new ApiErrorException("bad_schedule");
        DateTimeOffset[] dates = new DateTimeOffset[5];
        for (int i = 0; i < dates.Length; i++)
        {
            now = expression.GetNextOccurrence(now, tz)?.ToUniversalTime() ?? throw new ApiErrorException("bad_schedule");
            dates[i] = now;
        }
        return dates;
    }
}
