using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Portal.Business.TaskItem.Abstractions;

public interface ITaskItemService
{
    Task<Guid> Create(TaskItemCreateRequestDto request, CancellationToken ct);
    Task<Guid> Update(Guid id, TaskItemUpdateRequestDto request, CancellationToken ct);
    Task<TaskItemDto[]> List(int offset, int limit, CancellationToken ct);
    Task<TaskItemDto[]> History(Guid id, CancellationToken ct);
    Task<TodayDto> Today(CancellationToken ct);
}
