namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Wall-clock times in a time zone. Every feature that turns a local time into an instant uses these, so a change to
// daylight-saving time means the same everywhere.
public static class LocalTime
{
    // The zone with this IANA name, or null.
    public static TimeZoneInfo? Find(string? zone) =>
        zone is { Length: > 0 and <= 100 }
        && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found)
        && (found.HasIanaId || zone == "UTC")
            ? found
            : null;

    // A wall-clock time in a zone. A time the zone skips moves forward. A repeated time takes its first instant.
    public static DateTimeOffset ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }
        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
