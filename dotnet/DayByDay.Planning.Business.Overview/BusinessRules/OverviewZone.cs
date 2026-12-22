using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Planning.Business.Overview.BusinessRules;

internal static class OverviewZone
{
    // The local date in the zone, or the date the caller named.
    public static DateOnly Today(string zone, DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, Find(zone));
        return DateOnly.FromDateTime(local.DateTime);
    }

    public static TimeZoneInfo Find(string? zone)
    {
        if (
            string.IsNullOrWhiteSpace(zone)
            || zone.Length > 64
            || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found)
        )
        {
            throw ApiErrorException.Rejected(
                "invalid_zone",
                "zone",
                "Use an IANA time zone, such as America/Toronto."
            );
        }
        return found;
    }
}
