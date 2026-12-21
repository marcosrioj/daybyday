using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.CompleteTaskDay;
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
public sealed class TasksService(ISender sender, OperationContext ops)
    : IGoogleTasksService,
        ITaskPatchService
{
    public async Task<GoogleTaskPageDto> List(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.List");
        return await sender.Send(new GetTasksQuery(), ct);
    }

    public async Task<GoogleTaskQueryPageDto> Search(GoogleTaskQueryDto filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        using var activity = FeatureTelemetry.Start("Tasks.Search");
        return await sender.Send(new SearchTasksQuery(filter), ct);
    }

    public async Task<GoogleTaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Changes");
        return await sender.Send(new GetTaskChangesQuery(sinceUtc), ct);
    }

    public async Task<GoogleTaskDto> Find(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Find");
        return await sender.Send(new FindTaskQuery(id), ct);
    }

    public async Task<GoogleTaskDto> Get(string id, string listId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Get");
        return await sender.Send(new GetTaskQuery(id, listId), ct);
    }

    public async Task<GoogleTaskOccurrencePageDto> Occurrences(
        DateOnly from,
        DateOnly to,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Tasks.Occurrences");
        return await sender.Send(new GetTaskOccurrencesQuery(from, to), ct);
    }

    public async Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Tasks.Create");
        return await sender.Send(new CreateTaskCommand(request), ct);
    }

    // A batch dispatches the single-record action once per item, in order. One failure never stops the others.
    public async Task<GoogleTaskBatchResultDto[]> CreateBatch(
        GoogleTaskBatchCreateItemDto[] items,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Tasks.CreateBatch");
        using var batch = ops.Begin();
        var rows = BatchRules.Items(items);
        var results = new GoogleTaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            try
            {
                var task = rows[index]?.Task ?? throw new ApiErrorException("invalid_google_task");
                results[index] = new(index, await sender.Send(new CreateTaskCommand(task), ct), true);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, null, error);
            }
        }
        return results;
    }

    public async Task<GoogleTaskBatchResultDto[]> UpdateBatch(
        GoogleTaskBatchUpdateItemDto[] items,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Tasks.UpdateBatch");
        using var batch = ops.Begin();
        var rows = BatchRules.Items(items);
        var results = new GoogleTaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var id = rows[index]?.Id;
            try
            {
                var item = rows[index];
                if (item?.Task == null || id == null)
                {
                    throw new ApiErrorException("invalid_google_task");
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

    public async Task<GoogleTaskBatchResultDto[]> PatchBatch(TaskPatchItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.PatchBatch");
        using var batch = ops.Begin();
        var rows = BatchRules.Items(items);
        var results = new GoogleTaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var id = rows[index]?.Id;
            try
            {
                var item = rows[index];
                if (item?.Task == null || id == null)
                {
                    throw new ApiErrorException("invalid_google_task");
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

    private static GoogleTaskBatchResultDto Failed(int index, string? id, Exception error)
    {
        var body = ApiErrorCatalog.Describe(error);
        return new(index, id, false, null, new(body.Code, body.Message, body.Details));
    }

    public async Task<string> Update(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct)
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

    public async Task<string> SetCompletion(
        string id,
        GoogleTaskCompletionRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Tasks.SetCompletion");
        return await sender.Send(new SetTaskCompletionCommand(id, request), ct);
    }

    public async Task<string> CompleteDay(string id, GoogleTaskDayRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Tasks.CompleteDay");
        return await sender.Send(new CompleteTaskDayCommand(id, request), ct);
    }

    public async Task<bool> Delete(string id, string listId, string etag, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Delete");
        return await sender.Send(new DeleteTaskCommand(id, listId, etag), ct);
    }
}
