using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Moves planning data between Google and the local database. The local data stays the source of truth.
public interface IPlanningSyncService
{
    // Copies Google Tasks and Google Calendar into the local tables. DryRun reports what would change and saves nothing.
    Task<ImportReportDto> Import(bool dryRun, CancellationToken ct);

    // Counts per sync state for tasks and events, with the retry state of the optional sync.
    Task<SyncStatusDto> Status(CancellationToken ct);

    // One run of the sync engine: pull what changed in Google, push the local edits Google has not seen.
    // With onlyIfDue, answers null when no poll, notification or retry is due yet.
    Task<SyncRunDto?> Run(bool onlyIfDue, CancellationToken ct);

    // Records that changed in both places. Nothing in them was overwritten.
    Task<SyncConflictPageDto> Conflicts(CancellationToken ct);

    // Keeps this app's version ("mine") or Google's ("google") of one conflicted task or event.
    Task<bool> Resolve(string kind, string id, string keep, CancellationToken ct);

    // A Google Calendar watch notification. False when the channel or its token is not recognised.
    Task<bool> Notify(Guid channelId, string token, string state, CancellationToken ct);
}
