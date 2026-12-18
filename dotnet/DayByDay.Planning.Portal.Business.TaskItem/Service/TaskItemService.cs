using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Portal.Business.TaskItem.Abstractions;
using DayByDay.Planning.Portal.Business.TaskItem.Commands.CreateTaskItem;
using DayByDay.Planning.Portal.Business.TaskItem.Commands.UpdateTaskItem;
using DayByDay.Planning.Portal.Business.TaskItem.Queries.GetTaskItemHistory;
using DayByDay.Planning.Portal.Business.TaskItem.Queries.GetTaskItemList;
using DayByDay.Planning.Portal.Business.TaskItem.Queries.GetToday;
using MediatR;

namespace DayByDay.Planning.Portal.Business.TaskItem.Service;

public sealed class TaskItemService(ISender sender) : ITaskItemService
{
    public async Task<Guid> Create(TaskItemCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("TaskItem.Create");
        return await sender.Send(new TaskItemsCreateTaskItemCommand(request), ct);
    }

    public async Task<Guid> Update(Guid id, TaskItemUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("TaskItem.Update");
        return await sender.Send(new TaskItemsUpdateTaskItemCommand(id, request), ct);
    }

    public async Task<TaskItemDto[]> List(int offset, int limit, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("TaskItem.List");
        return await sender.Send(new TaskItemsGetTaskItemListQuery(offset, limit), ct);
    }

    public async Task<TaskItemDto[]> History(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("TaskItem.History");
        return await sender.Send(new TaskItemsGetTaskItemHistoryQuery(id), ct);
    }

    public async Task<TodayDto> Today(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("TaskItem.Today");
        return await sender.Send(new TaskItemsGetTodayQuery(), ct);
    }
}
