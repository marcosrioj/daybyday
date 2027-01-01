using System.Globalization;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.EditTask;

internal sealed class EditTaskCommandHandler(
    TaskStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<EditTaskCommand, RecordEditResult>
{
    public async Task<RecordEditResult> Handle(EditTaskCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var row = await store.FindTask(db, command.Id, true, ct) ?? throw TaskStore.Missing();
        if (row.ReadOnly)
        {
            throw new ApiErrorException("task_read_only");
        }
        if (!Etags.Matches(command.Etag, row.Version))
        {
            throw ApiErrorException.Conflict;
        }
        var items = await store.Items(db, row.Id, ct);
        var before = TaskStore.Snapshot(row, items);
        var fields = TaskFields.Of(row);
        var operationId = ops.Next();
        var now = clock.GetUtcNow();
        var wasCompleted = row.Completed;
        var (from, to, moved) = await Apply(db, row, command.Edit, now, operationId, ct);
        var next =
            !wasCompleted && row.Completed && row.RecurrenceRule != null
                ? await Repeat(db, row, items, now, operationId, ct)
                : null;
        row.Version++;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
        // An edit of the completed state alone is a completion, whichever request it came from. The history and the
        // activity of the task call it that.
        var completion = command.Edit.OnlyCompletes;
        var operation =
            !completion ? "update"
            : row.Completed ? "complete"
            : "reopen";
        store.Record(db, row, operation, operationId, before, TaskStore.Snapshot(row, items), now);
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            // The task itself comes first, because it is the one the caller named.
            var list = new FieldChange("List", from.Title, to.Title);
            await log.Record(
                completion ? "task_completion" : "task_update",
                TaskStore.LogTarget(row),
                [.. fields.Changes(TaskFields.Of(row)), list, .. ops.Activity]
            );
            await log.RecordMany("task_update", moved.Select(TaskStore.LogTarget), list);
            if (next != null)
            {
                await log.Record(
                    "task_repeat",
                    TaskStore.LogTarget(next),
                    new FieldChange(
                        "Scheduled date",
                        TaskFields.Date(row.DueDate),
                        TaskFields.Date(next.DueDate)
                    )
                );
            }
        }
        return new(row.Id.ToString("D"), Etags.Of(row.Version));
    }

    // Answers the list the task was in, the one it is in now and the subtasks that moved with it.
    private async Task<(TaskListEntry From, TaskListEntry To, TaskEntry[] Moved)> Apply(
        PlanningDbContext db,
        TaskEntry row,
        TaskEdit edit,
        DateTimeOffset now,
        Guid operationId,
        CancellationToken ct
    )
    {
        var list = await db.TaskLists.FirstOrDefaultAsync(
            item => item.Id == row.ListId && item.UserId == store.UserId,
            ct
        ) ?? throw TaskStore.Missing();
        var from = list;
        TaskEntry[] moved = [];
        if (edit.ListId.Set)
        {
            var target = await store.FindList(db, edit.ListId.Value, false, ct) ?? throw TaskStore.Missing();
            if (target.Id != row.ListId)
            {
                if (row.ParentId != null)
                {
                    throw TaskRules.Invalid("listId", "Move the parent task to move its subtasks.");
                }
                row.ListId = target.Id;
                row.Position = await store.NextPosition(db, target.Id, ct);
                moved = await MoveSubtasks(db, row, target.Id, now, operationId, ct);
                list = target;
            }
        }
        if (edit.Title.Set)
        {
            row.Title = TaskRules.Title(edit.Title.Value);
        }
        if (edit.Description.Set)
        {
            row.Description = TaskRules.Description(edit.Description.Value);
        }
        if (edit.Append.Set && !string.IsNullOrEmpty(edit.Append.Value))
        {
            var glue = row.Description.Length == 0 || row.Description.EndsWith('\n') ? "" : "\n";
            row.Description = TaskRules.Description(row.Description + glue + edit.Append.Value);
        }
        if (edit.DueDate.Set)
        {
            row.DueDate = edit.DueDate.Value;
        }
        if (edit.Deadline.Set)
        {
            row.Deadline = edit.Deadline.Value;
        }
        if (edit.Priority.Set)
        {
            row.Priority = TaskRules.Priority(edit.Priority.Value);
        }
        if (edit.Estimate.Set)
        {
            row.EstimateMinutes = TaskRules.Estimate(edit.Estimate.Value);
        }
        if (edit.Reminders.Set)
        {
            row.RemindersJson = PlanningJson.Write(TaskRules.Reminders(edit.Reminders.Value));
        }
        if (edit.ParentId.Set)
        {
            if (edit.ParentId.Value == null)
            {
                row.ParentId = null;
            }
            else
            {
                var parent = await store.FindTask(db, edit.ParentId.Value, false, ct)
                    ?? throw TaskStore.Missing();
                TaskRules.Parent(parent, row.ListId, row.Id);
                if (
                    await db.Tasks.AnyAsync(child => child.ParentId == row.Id && child.DeletedUtc == null, ct)
                )
                {
                    throw TaskRules.Invalid("parentId", "A task with subtasks cannot become a subtask.");
                }
                row.ParentId = parent.Id;
            }
        }
        if (edit.Recurrence.Set)
        {
            row.RecurrenceRule = TaskRules.Recurrence(edit.Recurrence.Value);
        }
        TaskRules.Repeats(row.RecurrenceRule, row.DueDate, row.Deadline, row.ParentId != null);
        if (edit.Completed.Set && edit.Completed.Value != row.Completed)
        {
            row.Completed = edit.Completed.Value;
            row.CompletedUtc = row.Completed ? now : null;
        }
        return (from, list, moved);
    }

    private async Task<TaskEntry[]> MoveSubtasks(
        PlanningDbContext db,
        TaskEntry parent,
        Guid listId,
        DateTimeOffset now,
        Guid operationId,
        CancellationToken ct
    )
    {
        var children = await store.Subtasks(db, parent.Id, ct);
        foreach (var child in children)
        {
            var items = await store.Items(db, child.Id, ct);
            var before = TaskStore.Snapshot(child, items);
            child.ListId = listId;
            child.Version++;
            child.UpdatedUtc = now;
            child.SyncState = SyncStates.AfterLocalEdit(child.ExternalEtag, child.SyncState);
            store.Record(db, child, "update", operationId, before, TaskStore.Snapshot(child, items), now);
        }
        return children;
    }

    // A completed repeating task opens again on the next date of its rule, with its checklist unticked. COUNT bounds the
    // series, so each copy counts one less.
    private async Task<TaskEntry?> Repeat(
        PlanningDbContext db,
        TaskEntry done,
        TaskItemEntry[] items,
        DateTimeOffset now,
        Guid operationId,
        CancellationToken ct
    )
    {
        if (
            done.DueDate is not { } due
            || RecurrenceRule.TryParse(done.RecurrenceRule) is not { } rule
            || rule.Count is <= 1
            || rule.Next(due, due) is not { } date
        )
        {
            return null;
        }
        var text = done.RecurrenceRule!;
        if (rule.Count is { } count)
        {
            text = Regex.Replace(
                text,
                @"COUNT=\d+",
                "COUNT=" + (count - 1).ToString(CultureInfo.InvariantCulture),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            );
        }
        var copy = new TaskEntry
        {
            Id = Guid.NewGuid(),
            UserId = store.UserId,
            ListId = done.ListId,
            Title = done.Title,
            Description = done.Description,
            DueDate = date,
            Position = await store.NextPosition(db, done.ListId, ct),
            Priority = done.Priority,
            EstimateMinutes = done.EstimateMinutes,
            RemindersJson = "[]",
            RecurrenceRule = text,
            LinksJson = "[]",
            Source = store.Source,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = done.ExternalEtag == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
        db.Tasks.Add(copy);
        var fresh = items
            .Select(item => new TaskItemEntry
            {
                Id = Guid.NewGuid(),
                UserId = store.UserId,
                TaskId = copy.Id,
                NaturalKey = item.NaturalKey,
                Text = item.Text,
                Position = item.Position,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            })
            .ToArray();
        db.TaskItems.AddRange(fresh);
        store.Record(db, copy, "create", operationId, null, TaskStore.Snapshot(copy, fresh), now);
        return copy;
    }
}
