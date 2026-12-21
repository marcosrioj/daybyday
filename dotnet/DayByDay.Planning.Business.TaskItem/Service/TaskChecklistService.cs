using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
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

    public async Task<ChecklistItemResultDto[]> Upsert(
        string taskId,
        string? etag,
        ChecklistItemUpsertDto[] items,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Checklist.Upsert");
        var rows = BatchRules.Items(items);
        if (rows.GroupBy(row => row.Key?.Trim(), StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            throw new ApiErrorException("invalid_batch")
            {
                Details = new Dictionary<string, object?>
                {
                    ["field"] = "items",
                    ["reason"] = "Each key appears once.",
                },
            };
        }
        var outcomes = (await sender.Send(new UpsertChecklistItemsCommand(taskId, etag, rows), ct)).Split(
            '|'
        );
        var list = await sender.Send(new GetChecklistQuery(taskId), ct);
        return outcomes
            .Select(
                (outcome, index) =>
                {
                    var parts = outcome.Split(':', 2);
                    var item = list.Items.FirstOrDefault(row => row.Id == parts[1])
                        ?? throw new ApiErrorException("checklist_item_missing", 404);
                    return new ChecklistItemResultDto(index, rows[index].Key, parts[0], item);
                }
            )
            .ToArray();
    }
}
