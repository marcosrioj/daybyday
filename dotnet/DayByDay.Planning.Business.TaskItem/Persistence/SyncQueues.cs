using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// The retry and conflict bookkeeping that sits beside a record's own sync_state.
internal static class SyncQueues
{
    public const string Task = "task";
    public const string Event = "event";
    public const string List = "task_list";

    // Google keeps this many characters of a task or event description.
    public const int GoogleDescription = 8192;

    public const string BothSides = "changed_both_sides";

    public static Task<SyncQueueEntry?> Find(
        PlanningDbContext db,
        Guid userId,
        string kind,
        Guid recordId,
        CancellationToken ct
    ) =>
        db.SyncQueue.FirstOrDefaultAsync(
            row => row.UserId == userId && row.Kind == kind && row.RecordId == recordId,
            ct
        );

    // Both sides changed, or Google refused the edit for good. The record keeps its local edit, the queue keeps
    // Google's version beside it, and nothing is pushed or pulled until the owner chooses.
    public static async Task Conflict(
        PlanningDbContext db,
        Guid userId,
        string kind,
        Guid recordId,
        string? remoteJson,
        string reason,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var entry = await Find(db, userId, kind, recordId, ct);
        if (entry == null)
        {
            db.SyncQueue.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    Kind = kind,
                    RecordId = recordId,
                    State = SyncQueueEntry.Conflict,
                    NextAttemptUtc = now,
                    LastError = reason,
                    RemoteJson = remoteJson,
                    CreatedUtc = now,
                    UpdatedUtc = now,
                }
            );
            return;
        }
        entry.State = SyncQueueEntry.Conflict;
        entry.LastError = reason;
        entry.RemoteJson = remoteJson;
        entry.UpdatedUtc = now;
    }

    // Keeps the full local text when Google holds only the shortened copy this app pushed.
    public static bool KeepsFullText(bool truncated, string local, string remote) =>
        truncated
        && remote.Length <= GoogleDescription
        && local.Length > remote.Length
        && local.StartsWith(remote, StringComparison.Ordinal);

    // The text Google can hold. A pair of surrogate characters is never cut in half.
    public static string Shorten(string text, out bool truncated)
    {
        truncated = text.Length > GoogleDescription;
        if (!truncated)
        {
            return text;
        }
        var length = char.IsHighSurrogate(text[GoogleDescription - 1])
            ? GoogleDescription - 1
            : GoogleDescription;
        return text[..length];
    }
}
