using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.CreateTask;
using DayByDay.Planning.Business.TaskItem.Commands.CreateTasks;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteTask;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteTasks;
using DayByDay.Planning.Business.TaskItem.Commands.PatchTask;
using DayByDay.Planning.Business.TaskItem.Commands.PatchTasks;
using DayByDay.Planning.Business.TaskItem.Commands.SetTaskCompletion;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetTaskChanges;
using DayByDay.Planning.Business.TaskItem.Queries.GetTaskOccurrences;
using DayByDay.Planning.Business.TaskItem.Queries.GetTasks;
using DayByDay.Planning.Business.TaskItem.Queries.SearchTasks;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

// Tasks in the local database. The contract keeps its original names so existing clients keep working.
public sealed class TasksService(ISender sender) : ITasksService, ITaskPatchService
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
        return await sender.Send(new GetTaskQuery(id), ct);
    }

    public async Task<TaskDto> Get(string id, string listId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.Get");
        return await sender.Send(new GetTaskQuery(id, listId), ct);
    }

    public async Task<TaskOccurrencePageDto> Occurrences(
        DateOnly from,
        DateOnly to,
        int offset,
        int? limit,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Tasks.Occurrences");
        return await sender.Send(new GetTaskOccurrencesQuery(from, to, offset, limit), ct);
    }

    public async Task<string> Create(TaskCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Tasks.Create");
        return await sender.Send(new CreateTaskCommand(request), ct);
    }

    public async Task<TaskBatchResultDto[]> CreateBatch(TaskBatchCreateItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.CreateBatch");
        return await sender.Send(new CreateTasksCommand(items), ct);
    }

    public async Task<TaskBatchResultDto[]> PatchBatch(TaskPatchItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.PatchBatch");
        return await sender.Send(new PatchTasksCommand(items), ct);
    }

    public async Task<TaskBatchResultDto[]> DeleteBatch(TaskBatchDeleteItemDto[] items, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Tasks.DeleteBatch");
        return await sender.Send(new DeleteTasksCommand(items), ct);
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
