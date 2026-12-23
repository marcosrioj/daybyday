using DayByDay.Models.Planning.Dtos.Checklist;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface ITaskChecklistService
{
    Task<ChecklistDto> List(string taskId, CancellationToken ct);
    Task<string> Add(string taskId, string? etag, ChecklistItemCreateRequestDto item, CancellationToken ct);
    Task<bool> Update(string taskId, string itemId, ChecklistItemUpdateRequestDto item, CancellationToken ct);
    Task<bool> Delete(string taskId, string itemId, CancellationToken ct);
    Task<ChecklistUpsertResultDto> Upsert(
        string taskId,
        string? etag,
        ChecklistItemUpsertDto[] items,
        CancellationToken ct
    );
}
