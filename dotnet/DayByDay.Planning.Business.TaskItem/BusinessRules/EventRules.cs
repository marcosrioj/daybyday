using System.Globalization;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Limits and checks shared by every way of writing an event, plus the identity of one occurrence of a series.
internal static partial class EventRules
{
    public const int MaxTitle = 1024;
    public const int MaxDescription = 200_000;
    public const int MaxLocation = 1024;
    public const int MaxAttendees = 200;
    public const int MaxEvents = 1000;
    public const int MaxSeries = 500;
    public const int MaxDays = 62;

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

    [GeneratedRegex(@"^([0-9a-f]{32})_(\d{8}T\d{6}Z|\d{8})$")]
    private static partial Regex OccurrencePattern();

    // The ID of an occurrence is its series ID, an underscore and its original start. The same form
    // survives the occurrence becoming an exception, so a client's saved ID stays valid.
    public static string OccurrenceId(Guid series, DateTimeOffset? startUtc, DateOnly? startDate) =>
        series.ToString("N")
        + "_"
        + (
            startUtc is { } instant
                ? instant.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)
                : startDate!.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
        );

    public static bool TryOccurrence(
        string id,
        out Guid series,
        out DateTimeOffset? startUtc,
        out DateOnly? startDate
    )
    {
        series = Guid.Empty;
        startUtc = null;
        startDate = null;
        var match = OccurrencePattern().Match(id);
        if (!match.Success || !Guid.TryParseExact(match.Groups[1].Value, "N", out series))
        {
            return false;
        }
        var key = match.Groups[2].Value;
        if (key.Length == 8)
        {
            if (
                !DateOnly.TryParseExact(
                    key,
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var day
                )
            )
            {
                return false;
            }
            startDate = day;
            return true;
        }
        if (
            !DateTimeOffset.TryParseExact(
                key,
                "yyyyMMdd'T'HHmmss'Z'",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var instant
            )
        )
        {
            return false;
        }
        startUtc = instant;
        return true;
    }

    public static TimeZoneInfo Zone(string? zone) =>
        zone is { Length: > 0 and <= 100 }
        && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found)
        && (found.HasIanaId || zone == "UTC")
            ? found
            : throw Invalid("zone", "Use an IANA time zone such as America/Toronto.");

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

    public static string Title(string? title)
    {
        var text = title?.Trim() ?? "";
        return text.Length is >= 1 and <= MaxTitle
            ? text
            : throw Invalid("title", $"Use 1 to {MaxTitle} characters.");
    }

    public static string Description(string? description)
    {
        var text = description ?? "";
        return text.Length <= MaxDescription
            ? text
            : throw new ApiErrorException("description_too_long")
            {
                Details = new Dictionary<string, object?>
                {
                    ["field"] = "description",
                    ["limit"] = MaxDescription,
                    ["length"] = text.Length,
                },
            };
    }

    public static string Location(string? location)
    {
        var text = location?.Trim() ?? "";
        return text.Length <= MaxLocation
            ? text
            : throw Invalid("location", $"Use at most {MaxLocation} characters.");
    }

    public static string Visibility(string? value) =>
        value is null or "default" or "public" or "private" or "confidential"
            ? value ?? "default"
            : throw Invalid("visibility", "Use default, public, private or confidential.");

    public static string Transparency(string? value) =>
        value is null or "opaque" or "transparent"
            ? value ?? "opaque"
            : throw Invalid("transparency", "Use opaque or transparent.");

    public static string? Colour(string? value) =>
        value == null || value == "default" ? null
        : Colours.Contains(value) ? value
        : throw Invalid("colorId", "Use default or 1 to 11.");

    public static (string Mode, CalendarReminderDto[] Reminders) Reminders(
        string? mode,
        CalendarReminderDto[]? reminders
    )
    {
        mode ??= reminders is { Length: > 0 } ? "custom" : "default";
        if (
            mode is not ("default" or "none" or "custom")
            || (mode != "custom" && reminders is { Length: > 0 })
        )
        {
            throw Invalid("reminderMode", "Use default, none or custom with reminders.");
        }
        if (mode != "custom")
        {
            return (mode, []);
        }
        if (reminders is not { Length: >= 1 and <= 5 })
        {
            throw Invalid("reminders", "Use 1 to 5 reminders.");
        }
        foreach (var reminder in reminders)
        {
            if (reminder is not { Method: "email" or "popup", Minutes: >= 0 and <= 40320 })
            {
                throw Invalid("reminders", "Use method email or popup and 0 to 40320 minutes.");
            }
        }
        return (mode, reminders);
    }

    public static CalendarAttendeeDto[] Attendees(CalendarAttendeeDto[]? attendees)
    {
        if (attendees == null)
        {
            return [];
        }
        if (attendees.Length > MaxAttendees)
        {
            throw Invalid("attendees", $"Use at most {MaxAttendees} attendees.");
        }
        var result = new List<CalendarAttendeeDto>();
        foreach (var attendee in attendees)
        {
            var email = attendee?.Email?.Trim() ?? "";
            if (
                email.Length is < 3 or > 320
                || email.Count(c => c == '@') != 1
                || email.StartsWith('@')
                || email.EndsWith('@')
                || email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '<' or '>' or ',' or ';')
            )
            {
                throw Invalid("attendees", "Each attendee needs one valid email address.");
            }
            if (attendee!.Response is not ("needsAction" or "accepted" or "declined" or "tentative"))
            {
                throw Invalid("attendees", "Use needsAction, accepted, declined or tentative.");
            }
            var name = attendee.Name?.Trim();
            if (name is { Length: > 200 })
            {
                throw Invalid("attendees", "A name holds at most 200 characters.");
            }
            result.Add(
                attendee with
                {
                    Email = email.ToLowerInvariant(),
                    Name = string.IsNullOrEmpty(name) ? null : name,
                }
            );
        }
        return result.DistinctBy(item => item.Email, StringComparer.Ordinal).ToArray();
    }

    public static string? MeetingLink(string? link) =>
        string.IsNullOrWhiteSpace(link)
            ? null
            : MeetingLinks.Secure(link)
                ?? throw Invalid(
                    "meetingLink",
                    $"Use an https link of at most {MeetingLinks.MaxLength} characters without a user name or password."
                );

    public static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_calendar_event", field, reason);

    public static ApiErrorException InvalidRange(string field, string reason) =>
        ApiErrorException.Rejected("invalid_calendar_range", field, reason);

    // The dates that one read of the calendar or of repeating tasks covers.
    public static void Range(DateOnly from, DateOnly to)
    {
        if (from == default)
        {
            throw InvalidRange("from", "Use a date as YYYY-MM-DD.");
        }
        if (to.DayNumber - from.DayNumber is < 1 or > MaxDays)
        {
            throw InvalidRange("to", $"Use 1 to {MaxDays} days. It is the day after the last one you want.");
        }
    }
}
