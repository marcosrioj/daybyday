using System.Text.Json;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.ImportPlanning;
using DayByDay.Planning.Business.TaskItem.Commands.NotifySync;
using DayByDay.Planning.Business.TaskItem.Commands.ResolveSyncConflict;
using DayByDay.Planning.Business.TaskItem.Commands.RunSync;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Queries.GetSyncConflicts;
using DayByDay.Planning.Business.TaskItem.Queries.GetSyncStatus;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class PlanningSyncService(ISender sender) : IPlanningSyncService
{
    public async Task<ImportReportDto> Import(bool dryRun, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Import");
        var json = await sender.Send(new ImportPlanningCommand(dryRun), ct);
        return JsonSerializer.Deserialize<ImportReportDto>(json, PlanningJson.Options)!;
    }

    public async Task<SyncStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Status");
        return await sender.Send(new GetSyncStatusQuery(), ct);
    }

    public async Task<SyncRunDto?> Run(bool onlyIfDue, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Run");
        var json = await sender.Send(new RunSyncCommand(onlyIfDue), ct);
        return JsonSerializer.Deserialize<SyncRunDto>(json, PlanningJson.Options);
    }

    public async Task<SyncConflictPageDto> Conflicts(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Conflicts");
        return await sender.Send(new GetSyncConflictsQuery(), ct);
    }

    public async Task<bool> Resolve(string kind, string id, string keep, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Resolve");
        return await sender.Send(new ResolveSyncConflictCommand(kind, id, keep), ct);
    }

    public async Task<bool> Notify(Guid channelId, string token, string state, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("PlanningSync.Notify");
        return await sender.Send(new NotifySyncCommand(channelId, token, state), ct);
    }
}
