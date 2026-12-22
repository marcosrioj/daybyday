using System.Text.Json;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Sync;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal sealed record GoogleEvent(
    string Id,
    string Etag,
    string? Status,
    string? Summary,
    string? Description,
    GoogleEvent.When? Start,
    GoogleEvent.When? End,
    string? RecurringEventId,
    GoogleEvent.When? OriginalStartTime,
    string[]? Recurrence,
    bool Locked,
    string? EventType,
    GoogleEvent.OrganizerInfo? Organizer,
    string? Location,
    string? Visibility,
    string? Transparency,
    string? ColorId,
    GoogleEvent.ReminderSettings? Reminders,
    string? HtmlLink,
    string? HangoutLink,
    JsonElement[]? Attendees,
    GoogleEvent.Properties? ExtendedProperties,
    DateTimeOffset? Created = null,
    DateTimeOffset? Updated = null,
    GoogleEvent.Conference? ConferenceData = null
)
{
    internal const string CompletionKey = "dayByDayCompleted";

    internal sealed record Properties(Dictionary<string, string>? Private);

    internal sealed record When(DateOnly? Date, DateTimeOffset? DateTime, string? TimeZone);

    internal sealed record ReminderSettings(bool UseDefault, CalendarReminderDto[]? Overrides)
    {
        internal string Mode =>
            UseDefault ? "default"
            : Overrides is { Length: > 0 } ? "custom"
            : "none";
    }

    internal sealed record OrganizerInfo(bool Self);

    internal sealed record Conference(EntryPoint[]? EntryPoints);

    internal sealed record EntryPoint(string? EntryPointType, string? Uri);

    internal sealed record Page(string? AccessRole, GoogleEvent[]? Items, string? NextPageToken);

    private bool Recurring => RecurringEventId != null || OriginalStartTime != null || Recurrence != null;

    // Google omits recurrence on instances and retains the original start even after a move.
    private bool HasSingleTarget =>
        !Recurring
        || (
            Recurrence == null
            && !string.IsNullOrWhiteSpace(RecurringEventId)
            && RecurringEventId != Id
            && OriginalStartTime is { Date: not null, DateTime: null } or { Date: null, DateTime: not null }
        );

    // The sync engine may edit a series master, writing its fields and repeat rule together. An occurrence or a
    // series that someone else owns is still refused.
    internal bool EditableSeries =>
        Recurrence != null
        && RecurringEventId == null
        && OriginalStartTime == null
        && !Locked
        && Organizer is { Self: true }
        && EventType is null or "default";

    internal bool ReadOnly =>
        Locked || Organizer is not { Self: true } || EventType is not (null or "default") || !HasSingleTarget;

    // The event in the shape every provider shares. Google sends a cancelled occurrence without its times.
    internal RemoteEvent ToRemote() =>
        new(
            Id,
            // An event always has an etag. A cancelled occurrence can come without one and is still a Google event.
            Etag ?? "",
            Summary ?? "",
            Description ?? "",
            Location ?? "",
            Moment(Start),
            Moment(End),
            RecurringEventId,
            Moment(OriginalStartTime),
            // The first RRULE line. Other lines such as EXDATE are removed occurrences, which arrive as cancelled
            // exceptions.
            Recurrence?.FirstOrDefault(line => line.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase)),
            Status == "cancelled",
            Visibility ?? "default",
            Transparency ?? "opaque",
            ColorId,
            Reminders?.Mode ?? "default",
            Reminders?.Overrides ?? [],
            People(),
            JoinLink(),
            GoogleLink.ToGoogle(HtmlLink),
            ExtendedProperties?.Private?.GetValueOrDefault(CompletionKey) == Id,
            Locked || Organizer is not { Self: true } || EventType is not (null or "default"),
            Created
        );

    // Every meeting service adds its video entry point to the conference. Only Meet also fills hangoutLink.
    private string? JoinLink() =>
        (ConferenceData?.EntryPoints ?? [])
            .Where(point => point.EntryPointType == "video")
            .Select(point => MeetingLinks.Secure(point.Uri))
            .FirstOrDefault(link => link != null)
        ?? GoogleLink.ToGoogle(HangoutLink);

    private static RemoteMoment? Moment(When? when) =>
        when == null ? null : new(when.Date, when.DateTime?.ToUniversalTime(), when.TimeZone);

    private CalendarAttendeeDto[] People() =>
        (Attendees ?? [])
            .Select(element =>
            {
                string? Text(string name) =>
                    element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                        ? value.GetString()
                        : null;
                var email = Text("email");
                if (string.IsNullOrWhiteSpace(email) || email.Length > 320)
                {
                    return null;
                }
                var name = Text("displayName");
                var response = Text("responseStatus");
                return new CalendarAttendeeDto(
                    email.Trim().ToLowerInvariant(),
                    string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                    response is "accepted" or "declined" or "tentative" ? response : "needsAction",
                    element.TryGetProperty("optional", out var flag) && flag.ValueKind == JsonValueKind.True
                );
            })
            .OfType<CalendarAttendeeDto>()
            .DistinctBy(attendee => attendee.Email)
            .Take(200)
            .ToArray();
}
