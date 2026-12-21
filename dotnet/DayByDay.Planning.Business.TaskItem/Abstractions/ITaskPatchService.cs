using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Partial edits. A field the caller leaves out is unchanged, and a null clears it where a task may be empty.
public interface ITaskPatchService
{
    Task<string> Patch(string id, TaskPatchDto patch, CancellationToken ct);
    Task<GoogleTaskBatchResultDto[]> PatchBatch(TaskPatchItemDto[] items, CancellationToken ct);
}
