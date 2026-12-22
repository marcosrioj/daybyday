using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// A task as it is sent to Google. Description is already shortened to what Google keeps.
internal sealed record TaskPush(
    string GoogleId,
    string GoogleListId,
    string Etag,
    string Title,
    string Description,
    DateOnly? DueDate,
    DateOnly? Deadline,
    bool Completed
);

// A series master also writes its repeat rule. A null Repeat leaves the rule at Google as it is, and a Repeat with no
// rule clears it. Rules are always written again from the parsed parts.
internal sealed record RepeatChange(string? Rule);

internal sealed record EventPush(
    string GoogleId,
    CalendarUpdateRequestDto Update,
    RepeatChange? Repeat = null
);

// A task that does not exist at Google yet. Description is already shortened to what Google keeps. Priority, estimate,
// reminders, checklist items and repeat rules have no place in Google Tasks and are not sent.
internal sealed record TaskCreate(
    string GoogleListId,
    string? GoogleParentId,
    string Title,
    string Description,
    DateOnly? DueDate,
    DateOnly? Deadline,
    bool Completed
);

// What Google assigned to a new record.
internal sealed record Created(string GoogleId, string Etag);

// An event that does not exist at Google yet. The draft carries the ID that Google keeps, so a retry never creates a
// second event. Attendees are never sent, so no invitation is emailed.
internal sealed record EventCreate(CalendarCreateRequestDto Draft, string? Rule);

internal sealed record WatchChannel(string ResourceId, DateTimeOffset Expires);

// Everything the sync engine needs from Google. The real implementation wraps the Tasks and Calendar adapters, so
// tests can replace Google with a fake and run the whole engine against a real database.
internal interface IGoogleSync
{
    // Reads the connected account in full. Null means Google is not connected.
    Task<ImportData?> Read(CancellationToken ct);

    // Each push answers the etag Google assigned. A stale etag throws the 409 conflict error.
    Task<string> PushTask(TaskPush push, CancellationToken ct);
    Task DeleteTask(string googleId, string googleListId, string etag, CancellationToken ct);
    Task<string> PushEvent(EventPush push, CancellationToken ct);
    Task DeleteEvent(string googleId, string etag, CancellationToken ct);
    Task RenameList(string googleId, string title, CancellationToken ct);

    // A new list answers the ID Google assigned. A deleted list takes its tasks with it, so the engine counts first.
    Task<string> CreateList(string title, CancellationToken ct);
    Task DeleteList(string googleId, CancellationToken ct);
    Task<int> CountListTasks(string googleId, CancellationToken ct);

    // Creates a record that has no Google counterpart. A task answers the ID and etag Google assigned, an event the
    // etag of the event created with the ID in the draft. A duplicate event ID throws the 409 conflict error.
    Task<Created> CreateTask(TaskCreate create, CancellationToken ct);
    Task<string> CreateEvent(EventCreate create, CancellationToken ct);

    // The record as Google holds it now, as JSON, or null when Google no longer has it.
    Task<string?> ReadTask(string googleId, string googleListId, CancellationToken ct);
    Task<string?> ReadEvent(string googleId, CancellationToken ct);

    Task<WatchChannel> Watch(Guid channelId, string address, string token, CancellationToken ct);
    Task StopChannel(Guid channelId, string resourceId, CancellationToken ct);
}
