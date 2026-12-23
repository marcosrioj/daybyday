using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// A task as it is sent to a provider. Description is already shortened to what the provider keeps.
internal sealed record TaskPush(
    string ExternalId,
    string ExternalListId,
    string Etag,
    string Title,
    string Description,
    DateOnly? DueDate,
    DateOnly? Deadline,
    bool Completed
);

// A series master also writes its repeat rule. A null Repeat leaves the provider's rule as it is, and a Repeat with no
// rule clears it. Rules are always written again from the parsed parts.
internal sealed record RepeatChange(string? Rule);

internal sealed record EventPush(
    string ExternalId,
    CalendarUpdateRequestDto Update,
    RepeatChange? Repeat = null
);

// A task that does not exist at the provider yet. Priority, estimate, reminders, checklist items and repeat rules stay
// here, because a provider's task list may have no place for them.
internal sealed record TaskCreate(
    string ExternalListId,
    string? ExternalParentId,
    string Title,
    string Description,
    DateOnly? DueDate,
    DateOnly? Deadline,
    bool Completed
);

// A task that goes to another list, under another task or to the top level, where it has no parent.
internal sealed record TaskMove(
    string ExternalId,
    string Etag,
    string FromListId,
    string ToListId,
    string? ExternalParentId
);

// What the provider assigned to a new record.
internal sealed record Created(string ExternalId, string Etag);

// An event that does not exist at the provider yet. The draft's ID names this one create, so a retry after a lost
// answer never makes a second event. Attendees are never sent, so no invitation is emailed.
internal sealed record EventCreate(CalendarCreateRequestDto Draft, string? Rule);

internal sealed record WatchChannel(string ResourceId, DateTimeOffset Expires);

// A date for an all-day event, or an instant with its time zone.
internal sealed record RemoteMoment(DateOnly? Date, DateTimeOffset? Utc, string? Zone);

// An event as a provider holds it: a single event, a series, or one changed or cancelled occurrence of a series.
// MeetingLink is where people join its video meeting, and WebLink is its own page at the provider.
internal sealed record RemoteEvent(
    string Id,
    string Etag,
    string Title,
    string Description,
    string Location,
    RemoteMoment? Start,
    RemoteMoment? End,
    string? SeriesId,
    RemoteMoment? OriginalStart,
    string? RecurrenceRule,
    bool Cancelled,
    string Visibility,
    string Transparency,
    string? ColorId,
    string ReminderMode,
    CalendarReminderDto[] Reminders,
    CalendarAttendeeDto[] Attendees,
    string? MeetingLink,
    string? WebLink,
    bool Completed,
    bool ReadOnly,
    DateTimeOffset? CreatedUtc
);

// What one full read of a connected account returned.
internal sealed record ImportData(TaskListDto[] Lists, TaskDto[] Tasks, RemoteEvent[] Events);

// Everything the sync needs from a provider of tasks and calendars. A new provider implements this interface,
// is registered beside the others, and needs no change in the sync or the stored records. An implementation maps its
// own failures to the shared codes: provider_disconnected, provider_reconnect, provider_denied, provider_busy,
// provider_limit, provider_unavailable, task_missing, task_read_only, invalid_task, calendar_event_missing,
// event_read_only, invalid_calendar_event, and the 409 conflict for a stale etag.
internal interface IPlanningProvider
{
    // The stable ID saved with every linked record, such as "google", and the name used in notes.
    string Id { get; }
    string Name { get; }

    // How many characters of a description the provider keeps.
    int MaxDescription { get; }

    // A stable ID of the account the current user connected with tasks and calendars allowed, or null when there is
    // none. Never calls the provider.
    string? Account { get; }

    // Reads the connected account in full. Null means it is not connected.
    Task<ImportData?> Read(CancellationToken ct);

    // Each push answers the etag the provider assigned. A stale etag throws the 409 conflict error.
    Task<string> PushTask(TaskPush push, CancellationToken ct);
    Task DeleteTask(string externalId, string externalListId, string etag, CancellationToken ct);
    Task<string> PushEvent(EventPush push, CancellationToken ct);
    Task DeleteEvent(string externalId, string etag, CancellationToken ct);

    // Answers what the task is called in its new place. Its subtasks may go with it to another list or stay, and the sync
    // looks.
    Task<Created> MoveTask(TaskMove move, CancellationToken ct);

    // Brings back an event that was deleted there, with the fields of the push. It keeps what this app does not send, such
    // as its guests. Answers its etag, or null when the provider does not keep it any more.
    Task<string?> RestoreEvent(EventPush push, CancellationToken ct);

    Task RenameList(string externalId, string title, CancellationToken ct);

    // A new list answers the ID the provider assigned. A deleted list may take its tasks with it, so the sync counts
    // first.
    Task<string> CreateList(string title, CancellationToken ct);
    Task DeleteList(string externalId, CancellationToken ct);
    Task<int> CountListTasks(string externalId, CancellationToken ct);

    // Creates a record the provider does not hold. An event that an earlier create already made is answered instead of
    // made again.
    Task<Created> CreateTask(TaskCreate create, CancellationToken ct);
    Task<Created> CreateEvent(EventCreate create, CancellationToken ct);

    // The record as the provider holds it now, or null when it no longer has it.
    Task<TaskDto?> ReadTask(string externalId, string externalListId, CancellationToken ct);
    Task<RemoteEvent?> ReadEvent(string externalId, CancellationToken ct);

    // One occurrence of a series, found by its original start, also when it was cancelled. Null when the series has none
    // there.
    Task<RemoteEvent?> ReadOccurrence(
        string externalSeriesId,
        DateTimeOffset? originalStartUtc,
        DateOnly? originalStartDate,
        CancellationToken ct
    );

    // Asks the provider to call the address when the calendar changes.
    Task<WatchChannel> Watch(Guid channelId, string address, string token, CancellationToken ct);
    Task StopChannel(Guid channelId, string resourceId, CancellationToken ct);
}
