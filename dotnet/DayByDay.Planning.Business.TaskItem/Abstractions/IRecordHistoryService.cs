using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IRecordHistoryService
{
    Task<RecordVersionPageDto> List(
        string kind,
        string? recordId,
        int offset,
        int limit,
        CancellationToken ct
    );
    Task<UndoResultDto> Undo(string? kind, string? recordId, string? operation, CancellationToken ct);
}
