using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// One partial edit of an event, whichever contract it came from.
internal sealed record EventEdit(
    string Scope,
    Opt<string> Title,
    Opt<string> Description,
    Opt<string> Append,
    Opt<string?> Zone,
    Opt<DateOnly?> DueDate,
    Opt<DateOnly?> EndDate,
    Opt<DateTimeOffset?> StartUtc,
    Opt<DateTimeOffset?> EndUtc,
    Opt<string?> Location,
    Opt<string?> Visibility,
    Opt<string?> Transparency,
    Opt<string?> ColorId,
    Opt<string?> ReminderMode,
    Opt<CalendarReminderDto[]?> Reminders,
    Opt<CalendarAttendeeDto[]?> Attendees,
    Opt<string?> MeetingLink,
    Opt<string?> Recurrence,
    int? Interval,
    int? Count,
    DateOnly? Until,
    string[]? Days
)
{
    // The original full-update contract: title, description, zone and the schedule are always sent.
    public static EventEdit From(CalendarUpdateRequestDto request) =>
        new(
            "auto",
            Opt<string>.Of(request.Title),
            Opt<string>.Of(request.Description),
            Opt<string>.None,
            Opt<string?>.Of(request.Zone),
            Opt<DateOnly?>.Of(request.DueDate),
            Opt<DateOnly?>.Of(request.EndDate),
            Opt<DateTimeOffset?>.Of(request.StartUtc),
            Opt<DateTimeOffset?>.Of(request.EndUtc),
            request.Location != null ? Opt<string?>.Of(request.Location) : Opt<string?>.None,
            request.Visibility != null ? Opt<string?>.Of(request.Visibility) : Opt<string?>.None,
            request.Transparency != null ? Opt<string?>.Of(request.Transparency) : Opt<string?>.None,
            request.ColorId != null ? Opt<string?>.Of(request.ColorId) : Opt<string?>.None,
            request.ReminderMode != null ? Opt<string?>.Of(request.ReminderMode) : Opt<string?>.None,
            request.Reminders != null
                ? Opt<CalendarReminderDto[]?>.Of(request.Reminders)
                : Opt<CalendarReminderDto[]?>.None,
            request.Attendees != null
                ? Opt<CalendarAttendeeDto[]?>.Of(request.Attendees)
                : Opt<CalendarAttendeeDto[]?>.None,
            request.MeetingLink != null ? Opt<string?>.Of(request.MeetingLink) : Opt<string?>.None,
            Opt<string?>.None,
            null,
            null,
            null,
            null
        );

    public static EventEdit From(EventPatchDto patch)
    {
        Opt<T> Pick<T>(string field, T? value) => patch.Has(field) ? Opt<T>.Of(value) : Opt<T>.None;
        return new(
            patch.Scope ?? "auto",
            Pick(nameof(EventPatchDto.Title), patch.Title),
            Pick(nameof(EventPatchDto.Description), patch.Description),
            Pick(nameof(EventPatchDto.DescriptionAppend), patch.DescriptionAppend),
            Pick<string?>(nameof(EventPatchDto.Zone), patch.Zone),
            Pick<DateOnly?>(nameof(EventPatchDto.DueDate), patch.DueDate),
            Pick<DateOnly?>(nameof(EventPatchDto.EndDate), patch.EndDate),
            Pick<DateTimeOffset?>(nameof(EventPatchDto.StartUtc), patch.StartUtc),
            Pick<DateTimeOffset?>(nameof(EventPatchDto.EndUtc), patch.EndUtc),
            Pick<string?>(nameof(EventPatchDto.Location), patch.Location),
            Pick<string?>(nameof(EventPatchDto.Visibility), patch.Visibility),
            Pick<string?>(nameof(EventPatchDto.Transparency), patch.Transparency),
            Pick<string?>(nameof(EventPatchDto.ColorId), patch.ColorId),
            Pick<string?>(nameof(EventPatchDto.ReminderMode), patch.ReminderMode),
            Pick<CalendarReminderDto[]?>(nameof(EventPatchDto.Reminders), patch.Reminders),
            Pick<CalendarAttendeeDto[]?>(nameof(EventPatchDto.Attendees), patch.Attendees),
            Pick<string?>(nameof(EventPatchDto.MeetingLink), patch.MeetingLink),
            Pick<string?>(nameof(EventPatchDto.Recurrence), patch.Recurrence),
            patch.RecurrenceInterval,
            patch.RecurrenceCount,
            patch.RecurrenceUntil,
            patch.RecurrenceDays
        );
    }

    public bool ChangesSchedule =>
        DueDate.Set || EndDate.Set || StartUtc.Set || EndUtc.Set || Zone.Set || Recurrence.Set;
}
