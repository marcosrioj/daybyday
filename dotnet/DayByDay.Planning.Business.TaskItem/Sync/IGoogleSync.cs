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

internal sealed record EventPush(string GoogleId, CalendarUpdateRequestDto Update);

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

    // The record as Google holds it now, as JSON, or null when Google no longer has it.
    Task<string?> ReadTask(string googleId, string googleListId, CancellationToken ct);
    Task<string?> ReadEvent(string googleId, CancellationToken ct);

    Task<WatchChannel> Watch(Guid channelId, string address, string token, CancellationToken ct);
    Task StopChannel(Guid channelId, string resourceId, CancellationToken ct);
}
