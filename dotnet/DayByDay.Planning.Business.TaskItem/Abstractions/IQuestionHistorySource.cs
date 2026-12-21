using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Lets the history of questions appear beside the history of tasks and events without planning knowing the knowledge module.
public interface IQuestionHistorySource
{
    Task<RecordVersionPageDto> List(string? recordId, int offset, int limit, CancellationToken ct);

    Task<UndoResultDto> Undo(string? recordId, string? operation, CancellationToken ct);
}
