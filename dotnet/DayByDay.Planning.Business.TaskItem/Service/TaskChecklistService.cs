using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.AddChecklistItem;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteChecklistItem;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateChecklistItem;
using DayByDay.Planning.Business.TaskItem.Commands.UpsertChecklistItems;
using DayByDay.Planning.Business.TaskItem.Queries.GetChecklist;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class TaskChecklistService(ISender sender) : ITaskChecklistService
{
    public async Task<ChecklistDto> List(string taskId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Checklist.List");
        return await sender.Send(new GetChecklistQuery(taskId), ct);
    }

    public async Task<string> Add(
        string taskId,
        string? etag,
        ChecklistItemCreateRequestDto item,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(item);
        using var activity = FeatureTelemetry.Start("Checklist.Add");
        return await sender.Send(new AddChecklistItemCommand(taskId, etag, item), ct);
    }

    public async Task<bool> Update(
        string taskId,
        string itemId,
        ChecklistItemUpdateRequestDto item,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(item);
        using var activity = FeatureTelemetry.Start("Checklist.Update");
        return await sender.Send(new UpdateChecklistItemCommand(taskId, itemId, item), ct);
    }

    public async Task<bool> Delete(string taskId, string itemId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Checklist.Delete");
        return await sender.Send(new DeleteChecklistItemCommand(taskId, itemId), ct);
    }

    public async Task<ChecklistUpsertResultDto> Upsert(
        string taskId,
        string? etag,
        ChecklistItemUpsertDto[] items,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Checklist.Upsert");
        return await sender.Send(new UpsertChecklistItemsCommand(taskId, etag, items), ct);
    }
}
