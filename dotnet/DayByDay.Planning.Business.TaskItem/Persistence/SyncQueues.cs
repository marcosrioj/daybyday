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

    // Both sides changed, or the provider refused the edit for good. The record keeps its local edit, the queue keeps
    // the provider's version beside it, and nothing is pushed or pulled until the user chooses.
    public static async Task Conflict(
        PlanningDbContext db,
        Guid userId,
        string provider,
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
                    Provider = provider,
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
        entry.Provider = provider;
        entry.State = SyncQueueEntry.Conflict;
        entry.LastError = reason;
        entry.RemoteJson = remoteJson;
        entry.UpdatedUtc = now;
    }

    // Keeps the full local text when the provider holds only the shortened copy this app pushed.
    public static bool KeepsFullText(bool truncated, string local, string remote, int limit) =>
        truncated
        && remote.Length <= limit
        && local.Length > remote.Length
        && local.StartsWith(remote, StringComparison.Ordinal);

    // The text the provider can hold. A pair of surrogate characters is never cut in half.
    public static string Shorten(string text, int limit, out bool truncated)
    {
        truncated = text.Length > limit;
        if (!truncated)
        {
            return text;
        }
        return text[..(char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit)];
    }
}
