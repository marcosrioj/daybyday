using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;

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
    DateTimeOffset? Updated = null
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

    // A copied or inherited marker must never complete another occurrence.
    internal bool Completed =>
        HasSingleTarget && ExtendedProperties?.Private?.GetValueOrDefault(CompletionKey) == Id;

    internal CalendarEventDto ToEvent(bool writable)
    {
        if (
            string.IsNullOrWhiteSpace(Id)
            || string.IsNullOrWhiteSpace(Etag)
            || Start is null
            || End is null
            || (Start.Date is null && Start.DateTime is null)
            || (Start.Date is not null && End.Date is null)
            || (Start.DateTime is not null && End.DateTime is null)
        )
        {
            throw new ApiErrorException("google_calendar_unavailable", 502);
        }

        return new CalendarEventDto(
            Id,
            Etag,
            Summary ?? "",
            Description ?? "",
            Start.Date,
            End.Date,
            Start.DateTime?.ToUniversalTime(),
            End.DateTime?.ToUniversalTime(),
            Recurring,
            !writable || ReadOnly,
            Location ?? "",
            Start.TimeZone,
            Visibility ?? "default",
            Transparency ?? "opaque",
            ColorId,
            Reminders?.Mode ?? "default",
            Reminders?.Overrides ?? [],
            RecurringEventId,
            GoogleLink.ToGoogle(HtmlLink),
            GoogleLink.ToGoogle(HangoutLink),
            Attendees?.Length ?? 0,
            Completed
        );
    }
}
