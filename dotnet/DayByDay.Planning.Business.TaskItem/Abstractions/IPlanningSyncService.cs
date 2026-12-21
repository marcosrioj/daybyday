using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Moves planning data between Google and the local database. The local data stays the source of truth.
public interface IPlanningSyncService
{
    // Copies Google Tasks and Google Calendar into the local tables. DryRun reports what would change and saves nothing.
    Task<ImportReportDto> Import(bool dryRun, CancellationToken ct);

    // Counts per sync state for tasks and events.
    Task<SyncStatusDto> Status(CancellationToken ct);
}
