using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTask;

// Deletes a task and its subtasks. They stay in the database, so an undo can bring them back.
internal sealed class DeleteTaskCommandHandler(
    TaskStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<DeleteTaskCommand, bool>
{
    public async Task<bool> Handle(DeleteTaskCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        if (
            ops.Current is { } batch
            && Guid.TryParse(command.Id, out var key)
            && await db.RecordVersions.AnyAsync(
                step =>
                    step.UserId == store.UserId
                    && step.OperationId == batch
                    && step.RecordId == key
                    && step.Operation == "delete",
                ct
            )
        )
        {
            // An earlier item of this batch deleted the task, as a subtask goes with its parent.
            return true;
        }
        var row = await store.FindTask(db, command.Id, true, ct) ?? throw TaskStore.Missing();
        if (!string.IsNullOrEmpty(command.ListId))
        {
            var list = await store.FindList(db, command.ListId, false, ct);
            if (list == null || list.Id != row.ListId)
            {
                throw TaskStore.Missing();
            }
        }
        if (row.ReadOnly)
        {
            throw new ApiErrorException("task_read_only");
        }
        if (!Etags.Matches(command.Etag, row.Version))
        {
            throw ApiErrorException.Conflict;
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        TaskEntry[] gone = [row, .. await store.Subtasks(db, row.Id, ct)];
        var fields = gone.Select(TaskFields.Of).ToArray();
        foreach (var task in gone)
        {
            var items = await store.Items(db, task.Id, ct);
            var before = TaskStore.Snapshot(task, items);
            task.DeletedUtc = now;
            task.Version++;
            task.UpdatedUtc = now;
            task.SyncState = SyncStates.AfterLocalEdit(task.ExternalEtag, task.SyncState);
            store.Record(db, task, "delete", operationId, before, TaskStore.Snapshot(task, items), now);
        }
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            foreach (var (task, before) in gone.Zip(fields))
            {
                await log.Record("task_delete", TaskStore.LogTarget(task), before.Changes(null));
            }
        }
        return true;
    }
}
