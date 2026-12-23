using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface ITasksService
{
    Task<TaskPageDto> List(CancellationToken ct);
    Task<TaskQueryPageDto> Search(TaskQueryDto filter, CancellationToken ct);
    Task<TaskDto> Get(string id, string listId, CancellationToken ct);
    Task<TaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct);
    Task<TaskDto> Find(string id, CancellationToken ct);

    // Without a limit it reads every date in the range.
    Task<TaskOccurrencePageDto> Occurrences(
        DateOnly from,
        DateOnly to,
        int offset,
        int? limit,
        CancellationToken ct
    );
    Task<string> Create(TaskCreateRequestDto request, CancellationToken ct);
    Task<TaskBatchResultDto[]> CreateBatch(TaskBatchCreateItemDto[] items, CancellationToken ct);
    Task<string> Update(string id, TaskUpdateRequestDto request, CancellationToken ct);
    Task<string> SetCompletion(string id, TaskCompletionRequestDto request, CancellationToken ct);
    Task<bool> Delete(string id, string listId, string etag, CancellationToken ct);
    Task<TaskBatchResultDto[]> DeleteBatch(TaskBatchDeleteItemDto[] items, CancellationToken ct);
}
