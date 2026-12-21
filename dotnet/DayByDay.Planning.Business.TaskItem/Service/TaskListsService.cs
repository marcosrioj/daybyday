using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.CreateTaskList;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteTaskList;
using DayByDay.Planning.Business.TaskItem.Commands.RenameTaskList;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

// Creates, renames and deletes the lists that hold tasks.
public sealed class TaskListsService(ISender sender) : ITaskListService
{
    public async Task<string> Create(string title, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("TaskLists.Create");
        return await sender.Send(new CreateTaskListCommand(title), ct);
    }

    public async Task<string> Rename(string id, string title, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("TaskLists.Rename");
        return await sender.Send(new RenameTaskListCommand(id, title), ct);
    }

    public async Task<bool> Delete(string id, string? moveToListId, bool deleteTasks, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("TaskLists.Delete");
        return await sender.Send(new DeleteTaskListCommand(id, moveToListId, deleteTasks), ct);
    }
}
