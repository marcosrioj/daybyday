using DayByDay.Models.Planning.Dtos.Calendar;

namespace DayByDay.Models.Planning.Dtos.Planner;

// A partial edit of an event or one occurrence. Etag is required. Absent leaves a field unchanged and null clears it
// where an event may be empty. Scope is occurrence (default) or series for a recurring event.
public sealed class EventPatchDto
{
    private readonly HashSet<string> present = [];

    // True when the caller sent the field, even as null. An absent field is left alone and a null clears it.
    public bool Has(string field) => present.Contains(field);

    private string? etagValue;
    public string? Etag
    {
        get => etagValue;
        set
        {
            etagValue = value;
            present.Add(nameof(Etag));
        }
    }

    // The event or occurrence to change. The HTTP route supplies it, so only MCP callers send it in the body.
    private string? idValue;
    public string? Id
    {
        get => idValue;
        set
        {
            idValue = value;
            present.Add(nameof(Id));
        }
    }

    private string? scopeValue;
    public string? Scope
    {
        get => scopeValue;
        set
        {
            scopeValue = value;
            present.Add(nameof(Scope));
        }
    }

    private string? titleValue;
    public string? Title
    {
        get => titleValue;
        set
        {
            titleValue = value;
            present.Add(nameof(Title));
        }
    }

    private string? descriptionValue;
    public string? Description
    {
        get => descriptionValue;
        set
        {
            descriptionValue = value;
            present.Add(nameof(Description));
        }
    }

    private string? descriptionAppendValue;
    public string? DescriptionAppend
    {
        get => descriptionAppendValue;
        set
        {
            descriptionAppendValue = value;
            present.Add(nameof(DescriptionAppend));
        }
    }

    private string? zoneValue;
    public string? Zone
    {
        get => zoneValue;
        set
        {
            zoneValue = value;
            present.Add(nameof(Zone));
        }
    }

    // First day of an all-day event.
    private DateOnly? dueDateValue;
    public DateOnly? DueDate
    {
        get => dueDateValue;
        set
        {
            dueDateValue = value;
            present.Add(nameof(DueDate));
        }
    }

    // Exclusive end of an all-day event.
    private DateOnly? endDateValue;
    public DateOnly? EndDate
    {
        get => endDateValue;
        set
        {
            endDateValue = value;
            present.Add(nameof(EndDate));
        }
    }

    private DateTimeOffset? startUtcValue;
    public DateTimeOffset? StartUtc
    {
        get => startUtcValue;
        set
        {
            startUtcValue = value;
            present.Add(nameof(StartUtc));
        }
    }

    private DateTimeOffset? endUtcValue;
    public DateTimeOffset? EndUtc
    {
        get => endUtcValue;
        set
        {
            endUtcValue = value;
            present.Add(nameof(EndUtc));
        }
    }

    private string? locationValue;
    public string? Location
    {
        get => locationValue;
        set
        {
            locationValue = value;
            present.Add(nameof(Location));
        }
    }

    private string? visibilityValue;
    public string? Visibility
    {
        get => visibilityValue;
        set
        {
            visibilityValue = value;
            present.Add(nameof(Visibility));
        }
    }

    private string? transparencyValue;
    public string? Transparency
    {
        get => transparencyValue;
        set
        {
            transparencyValue = value;
            present.Add(nameof(Transparency));
        }
    }

    private string? colorIdValue;
    public string? ColorId
    {
        get => colorIdValue;
        set
        {
            colorIdValue = value;
            present.Add(nameof(ColorId));
        }
    }

    private string? reminderModeValue;
    public string? ReminderMode
    {
        get => reminderModeValue;
        set
        {
            reminderModeValue = value;
            present.Add(nameof(ReminderMode));
        }
    }

    private CalendarReminderDto[]? remindersValue;
    public CalendarReminderDto[]? Reminders
    {
        get => remindersValue;
        set
        {
            remindersValue = value;
            present.Add(nameof(Reminders));
        }
    }

    // Replaces the list. null or [] clears it.
    private CalendarAttendeeDto[]? attendeesValue;
    public CalendarAttendeeDto[]? Attendees
    {
        get => attendeesValue;
        set
        {
            attendeesValue = value;
            present.Add(nameof(Attendees));
        }
    }

    private string? meetingLinkValue;
    public string? MeetingLink
    {
        get => meetingLinkValue;
        set
        {
            meetingLinkValue = value;
            present.Add(nameof(MeetingLink));
        }
    }

    // none, daily, weekly, monthly, yearly or an RRULE. Only for scope series.
    private string? recurrenceValue;
    public string? Recurrence
    {
        get => recurrenceValue;
        set
        {
            recurrenceValue = value;
            present.Add(nameof(Recurrence));
        }
    }

    private int? recurrenceIntervalValue;
    public int? RecurrenceInterval
    {
        get => recurrenceIntervalValue;
        set
        {
            recurrenceIntervalValue = value;
            present.Add(nameof(RecurrenceInterval));
        }
    }

    private int? recurrenceCountValue;
    public int? RecurrenceCount
    {
        get => recurrenceCountValue;
        set
        {
            recurrenceCountValue = value;
            present.Add(nameof(RecurrenceCount));
        }
    }

    private DateOnly? recurrenceUntilValue;
    public DateOnly? RecurrenceUntil
    {
        get => recurrenceUntilValue;
        set
        {
            recurrenceUntilValue = value;
            present.Add(nameof(RecurrenceUntil));
        }
    }

    private string[]? recurrenceDaysValue;
    public string[]? RecurrenceDays
    {
        get => recurrenceDaysValue;
        set
        {
            recurrenceDaysValue = value;
            present.Add(nameof(RecurrenceDays));
        }
    }
}
