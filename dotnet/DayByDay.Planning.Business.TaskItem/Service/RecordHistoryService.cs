using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.UndoRecordChange;
using DayByDay.Planning.Business.TaskItem.Queries.GetOperationRecords;
using DayByDay.Planning.Business.TaskItem.Queries.GetRecordVersions;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class RecordHistoryService(ISender sender, IQuestionHistorySource? questions = null)
    : IRecordHistoryService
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
        if (kind == "question")
        {
            return await (questions ?? throw TaskFilter.Invalid("kind", "Use task or event.")).List(
                recordId,
                offset,
                limit,
                ct
            );
        }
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
        if (kind == "question")
        {
            return await (questions ?? throw TaskFilter.Invalid("kind", "Use task or event.")).Undo(
                recordId,
                operation,
                ct
            );
        }
        Guid? named = null;
        if (!string.IsNullOrEmpty(operation))
        {
            named = Guid.TryParse(operation, out var parsed)
                ? parsed
                : throw TaskFilter.Invalid("operation", "Use an operation ID from the history.");
        }
        var undo = await sender.Send(new UndoRecordChangeCommand(kind, recordId, named), ct);
        return new(undo.ToString("D"), await sender.Send(new GetOperationRecordsQuery(undo), ct));
    }
}
