using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CopyProviderRecords;

// The pull half of the sync, which a manual import shares.
internal sealed record CopyProviderRecordsCommand(
    IPlanningProvider Provider,
    ImportData Data,
    bool DryRun = false,
    ImportMode Mode = ImportMode.Manual
) : IRequest<ImportReportDto>;
