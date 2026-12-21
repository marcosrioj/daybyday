using System.Text.Json;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.ImportGoogle;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Queries.GetSyncStatus;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class PlanningSyncService(ISender sender) : IPlanningSyncService
{
    public async Task<ImportReportDto> Import(bool dryRun, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Import");
        var json = await sender.Send(new ImportGoogleCommand(dryRun), ct);
        return JsonSerializer.Deserialize<ImportReportDto>(json, PlanningJson.Options)!;
    }

    public async Task<SyncStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Status");
        return await sender.Send(new GetSyncStatusQuery(), ct);
    }
}
