using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTaskList;

// Deletes a list. Its tasks move to another list or are deleted with it, and the caller has to say which.
internal sealed class DeleteTaskListCommandHandler(
    TaskStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<DeleteTaskListCommand, bool>
{
    public async Task<bool> Handle(DeleteTaskListCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var row = await store.FindList(db, command.Id, true, ct) ?? throw TaskStore.Missing();
        var tasks = await db
            .Tasks.Where(task =>
                task.UserId == store.UserId && task.ListId == row.Id && task.DeletedUtc == null
            )
            .OrderBy(task => task.Position)
            .ThenBy(task => task.Id)
            .ToArrayAsync(ct);
        if (command.MoveToListId != null && command.DeleteTasks)
        {
            throw TaskListRules.Invalid(
                "moveToListId",
                "Choose a destination for the tasks or delete them, not both."
            );
        }
        TaskListEntry? target = null;
        if (command.MoveToListId != null)
        {
            target = await store.FindList(db, command.MoveToListId, false, ct) ?? throw TaskStore.Missing();
            if (target.Id == row.Id)
            {
                throw TaskListRules.Invalid("moveToListId", "Choose another list.");
            }
        }
        if (tasks.Length > 0 && target == null && !command.DeleteTasks)
        {
            throw new ApiErrorException("task_list_not_empty", 409)
            {
                Details = new Dictionary<string, object?> { ["taskCount"] = tasks.Length },
            };
        }
        if (tasks.Any(task => task.ReadOnly))
        {
            throw new ApiErrorException("task_read_only");
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        var position = target == null ? 0 : await store.NextPosition(db, target.Id, ct);
        foreach (var task in tasks)
        {
            var items = await store.Items(db, task.Id, ct);
            var before = TaskStore.Snapshot(task, items);
            if (target != null)
            {
                task.ListId = target.Id;
                task.Position = position;
                position += TaskStore.PositionStep;
            }
            else
            {
                task.DeletedUtc = now;
            }
            task.Version++;
            task.UpdatedUtc = now;
            task.SyncState = SyncStates.AfterLocalEdit(task.ExternalEtag, task.SyncState);
            store.Record(
                db,
                task,
                target != null ? "update" : "delete",
                operationId,
                before,
                TaskStore.Snapshot(task, items),
                now
            );
        }
        row.DeletedUtc = now;
        row.Version++;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.ExternalId, row.SyncState);
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            await log.Record(
                "task_list_delete",
                $"list={row.Id:D}",
                new FieldChange("Name", row.Title, null)
            );
            await log.RecordMany(
                target == null ? "task_delete" : "task_update",
                tasks.Select(TaskStore.LogTarget),
                new FieldChange("List", row.Title, target?.Title)
            );
        }
        return true;
    }
}
