using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.CreateTask;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteTask;
using DayByDay.Planning.Business.TaskItem.Commands.PatchTask;
using DayByDay.Planning.Business.TaskItem.Commands.SetTaskCompletion;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateTask;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateTaskEtag;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Queries.FindTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetTaskChanges;
using DayByDay.Planning.Business.TaskItem.Queries.GetTaskOccurrences;
using DayByDay.Planning.Business.TaskItem.Queries.GetTasks;
using DayByDay.Planning.Business.TaskItem.Queries.SearchTasks;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

// Tasks in the local database. The contract keeps its original names so existing clients keep working.
public sealed class TasksService(ISender sender, OperationContext ops) : ITasksService, ITaskPatchService
{
    public async Task<TaskPageDto> List(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.List");
        return await sender.Send(new GetTasksQuery(), ct);
    }

    public async Task<TaskQueryPageDto> Search(TaskQueryDto filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        using var activity = FeatureTelemetry.Start("Tasks.Search");
        return await sender.Send(new SearchTasksQuery(filter), ct);
    }

    public async Task<TaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Changes");
        return await sender.Send(new GetTaskChangesQuery(sinceUtc), ct);
    }

    public async Task<TaskDto> Find(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Find");
        return await sender.Send(new FindTaskQuery(id), ct);
    }

    public async Task<TaskDto> Get(string id, string listId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Get");
        return await sender.Send(new GetTaskQuery(id, listId), ct);
    }

    public async Task<TaskOccurrencePageDto> Occurrences(DateOnly from, DateOnly to, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Occurrences");
        return await sender.Send(new GetTaskOccurrencesQuery(from, to), ct);
    }

    public async Task<string> Create(TaskCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Tasks.Create");
        return await sender.Send(new CreateTaskCommand(request), ct);
    }

    private const string ItemHint = "An item is incomplete. Send every field that the tool names.";

    // A batch dispatches the single-record action once per item, in order. One failure never stops the others.
    public async Task<TaskBatchResultDto[]> CreateBatch(TaskBatchCreateItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.CreateBatch");
        using var batch = ops.Begin();
        var rows = BatchRules.Items(items);
        var results = new TaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            try
            {
                var task = rows[index]?.Task ?? throw TaskRules.Invalid("items", ItemHint);
                var id = await sender.Send(new CreateTaskCommand(task), ct);
                results[index] = new(index, id, true, Existing: ops.Existing ? true : null);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, null, error);
            }
        }
        return results;
    }

    public async Task<TaskBatchResultDto[]> UpdateBatch(TaskBatchUpdateItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.UpdateBatch");
        using var batch = ops.Begin();
        var rows = BatchRules.Items(items);
        var results = new TaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var id = rows[index]?.Id;
            try
            {
                var item = rows[index];
                if (item?.Task == null || id == null)
                {
                    throw TaskRules.Invalid("items", ItemHint);
                }
                results[index] = new(
                    index,
                    id,
                    true,
                    await sender.Send(new UpdateTaskEtagCommand(id, item.Task), ct)
                );
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, id, error);
            }
        }
        return results;
    }

    public async Task<TaskBatchResultDto[]> PatchBatch(TaskPatchItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.PatchBatch");
        using var batch = ops.Begin();
        var rows = BatchRules.Items(items);
        var results = new TaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var id = rows[index]?.Id;
            try
            {
                var item = rows[index];
                if (item?.Task == null || id == null)
                {
                    throw TaskRules.Invalid("items", ItemHint);
                }
                results[index] = new(
                    index,
                    id,
                    true,
                    await sender.Send(new PatchTaskCommand(id, item.Task), ct)
                );
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, id, error);
            }
        }
        return results;
    }

    public async Task<TaskBatchResultDto[]> DeleteBatch(TaskBatchDeleteItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.DeleteBatch");
        using var batch = ops.Begin();
        var rows = BatchRules.Items(items);
        var results = new TaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var id = rows[index]?.Id;
            try
            {
                var item = rows[index] ?? throw TaskRules.Invalid("items", ItemHint);
                await sender.Send(new DeleteTaskCommand(item.Id, item.ListId, item.Etag), ct);
                results[index] = new(index, id, true);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, id, error);
            }
        }
        return results;
    }

    private static TaskBatchResultDto Failed(int index, string? id, Exception error)
    {
        var body = ApiErrorCatalog.Describe(error);
        return new(index, id, false, null, new(body.Code, body.Message, body.Details));
    }

    public async Task<string> Update(string id, TaskUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Tasks.Update");
        return await sender.Send(new UpdateTaskCommand(id, request), ct);
    }

    public async Task<string> Patch(string id, TaskPatchDto patch, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(patch);
        using var activity = FeatureTelemetry.Start("Tasks.Patch");
        await sender.Send(new PatchTaskCommand(id, patch), ct);
        return id;
    }

    public async Task<string> SetCompletion(string id, TaskCompletionRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Tasks.SetCompletion");
        return await sender.Send(new SetTaskCompletionCommand(id, request), ct);
    }

    public async Task<bool> Delete(string id, string listId, string etag, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Delete");
        return await sender.Send(new DeleteTaskCommand(id, listId, etag), ct);
    }
}
