using DayByDay.Models.Planning.Dtos.GoogleTask;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IGoogleTasksService
{
    Task<GoogleTaskPageDto> List(CancellationToken ct);
    Task<GoogleTaskDto> Get(string id, string listId, CancellationToken ct);
    Task<GoogleTaskOccurrencePageDto> Occurrences(DateOnly from, DateOnly to, CancellationToken ct);
    Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct);
    Task<string> Update(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct);
    Task<string> SetCompletion(string id, GoogleTaskCompletionRequestDto request, CancellationToken ct);
    Task<string> CompleteDay(string id, GoogleTaskDayRequestDto request, CancellationToken ct);
    Task<bool> Delete(string id, string listId, string etag, CancellationToken ct);
}
