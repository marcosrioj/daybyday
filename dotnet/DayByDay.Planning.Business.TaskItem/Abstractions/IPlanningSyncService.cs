using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Moves planning data between connected providers and the local database. The local data stays the source of truth.
public interface IPlanningSyncService
{
    // Copies the connected account's tasks and calendar into the local tables. DryRun reports and saves nothing.
    Task<ImportReportDto> Import(bool dryRun, CancellationToken ct);

    // Counts per sync state for tasks and events, with the retry state of the optional sync.
    Task<SyncStatusDto> Status(CancellationToken ct);

    // One run of the sync engine: pull what changed remotely, push the local edits the provider has not seen.
    // With onlyIfDue, answers null when no poll, notification or retry is due yet.
    Task<SyncRunDto?> Run(bool onlyIfDue, CancellationToken ct);

    // Records that changed in both places. Nothing in them was overwritten.
    Task<SyncConflictPageDto> Conflicts(CancellationToken ct);

    // Keeps this app's version ("mine") or the provider's ("theirs") of one conflicted task, event or list.
    Task<bool> Resolve(string kind, string id, string keep, CancellationToken ct);

    // A calendar watch notification. False when the channel or its token is not recognised.
    Task<bool> Notify(Guid channelId, string token, string state, CancellationToken ct);
}
