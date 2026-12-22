using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Partial edits. A field the caller leaves out is unchanged, and a null clears it where a task may be empty.
public interface ITaskPatchService
{
    Task<string> Patch(string id, TaskPatchDto patch, CancellationToken ct);
    Task<TaskBatchResultDto[]> PatchBatch(TaskPatchItemDto[] items, CancellationToken ct);
}
