using DayByDay.Models.Planning.Dtos.GoogleTask;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IGoogleTasksService
{
    Task<GoogleTaskPageDto> List(CancellationToken ct);
    Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct);
    Task<string> Update(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct);
    Task<bool> Delete(string id, string listId, string etag, CancellationToken ct);
}
