using Cronos;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Automation.Common.Domain.BusinessRules.Routine;

public static class Timeline
{
    public static DateTimeOffset[] Preview(string cron, string zone, DateTimeOffset now)
    {
        if (
            string.IsNullOrWhiteSpace(cron)
            || cron.Length > 128
            || string.IsNullOrWhiteSpace(zone)
            || zone.Length > 128
            || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var tz)
            || (!tz.HasIanaId && zone != "UTC")
            || !CronExpression.TryParse(cron, out var expression)
        )
        {
            throw new ApiErrorException("bad_schedule");
        }

        DateTimeOffset[] dates = new DateTimeOffset[5];
        for (int i = 0; i < dates.Length; i++)
        {
            now = expression.GetNextOccurrence(now, tz)?.ToUniversalTime()
                ?? throw new ApiErrorException("bad_schedule");
            dates[i] = now;
        }
        return dates;
    }
}
