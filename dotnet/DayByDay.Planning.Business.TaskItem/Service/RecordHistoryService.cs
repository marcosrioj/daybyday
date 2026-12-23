using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.UndoRecordChange;
using DayByDay.Planning.Business.TaskItem.Queries.GetRecordVersions;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class RecordHistoryService(ISender sender) : IRecordHistoryService
{
    public async Task<RecordVersionPageDto> List(
        string kind,
        string? recordId,
        int offset,
        int limit,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("History.List");
        return await sender.Send(new GetRecordVersionsQuery(kind, recordId, offset, limit), ct);
    }

    public async Task<UndoResultDto> Undo(
        string? kind,
        string? recordId,
        string? operation,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("History.Undo");
        return await sender.Send(new UndoRecordChangeCommand(kind, recordId, operation), ct);
    }
}
