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
    string[]? Recurrence,
    bool Locked,
    string? EventType,
    GoogleEvent.OrganizerInfo? Organizer
)
{
    internal sealed record When(DateOnly? Date, DateTimeOffset? DateTime);

    internal sealed record OrganizerInfo(bool Self);

    internal sealed record Page(string? AccessRole, GoogleEvent[]? Items, string? NextPageToken);

    // Expanded recurring instances can be edited individually. Never modify a whole series.
    internal bool ReadOnly =>
        Locked
        || Organizer is not { Self: true }
        || EventType is not (null or "default")
        || Recurrence is { Length: > 0 };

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
            RecurringEventId != null,
            !writable || ReadOnly
        );
    }
}
