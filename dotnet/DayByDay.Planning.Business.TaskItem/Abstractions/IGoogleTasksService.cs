using DayByDay.Models.Planning.Dtos.GoogleTask;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IGoogleTasksService
{
    Task<GoogleTaskPageDto> List(CancellationToken ct);
    Task<GoogleTaskQueryPageDto> Search(GoogleTaskQueryDto filter, CancellationToken ct);
    Task<GoogleTaskDto> Get(string id, string listId, CancellationToken ct);
    Task<GoogleTaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct);
    Task<GoogleTaskDto> Find(string id, CancellationToken ct);
    Task<GoogleTaskOccurrencePageDto> Occurrences(DateOnly from, DateOnly to, CancellationToken ct);
    Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct);
    Task<GoogleTaskBatchResultDto[]> CreateBatch(GoogleTaskBatchCreateItemDto[] items, CancellationToken ct);
    Task<GoogleTaskBatchResultDto[]> UpdateBatch(GoogleTaskBatchUpdateItemDto[] items, CancellationToken ct);
    Task<string> Update(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct);
    Task<string> SetCompletion(string id, GoogleTaskCompletionRequestDto request, CancellationToken ct);
    Task<string> CompleteDay(string id, GoogleTaskDayRequestDto request, CancellationToken ct);
    Task<bool> Delete(string id, string listId, string etag, CancellationToken ct);
}
