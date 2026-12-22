using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

internal sealed partial class TaskStore
{
    // ---- task lists ----

    private async Task RequireFreeTitle(PlanningDbContext db, string title, Guid? self, CancellationToken ct)
    {
        var lower = title.ToLowerInvariant();
        if (
            await db.TaskLists.AnyAsync(
                row =>
                    row.UserId == UserId
                    && row.DeletedUtc == null
                    && row.Id != self
                    && row.Title.ToLower() == lower,
                ct
            )
        )
        {
            throw TaskListRules.Invalid("title", "Another list already has this name.");
        }
    }

    public async Task<string> CreateList(string title, CancellationToken ct)
    {
        var name = TaskListRules.Title(title);
        await using var db = await Open(ct);
        var lists = db.TaskLists.Where(row => row.UserId == UserId && row.DeletedUtc == null);
        if (await lists.CountAsync(ct) >= TaskListRules.MaxLists)
        {
            throw TaskListRules.Invalid("title", $"Use at most {TaskListRules.MaxLists} lists.");
        }
        await RequireFreeTitle(db, name, null, ct);
        var now = clock.GetUtcNow();
        var row = new TaskListEntry
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            Title = name,
            Position = (await lists.MaxAsync(item => (int?)item.Position, ct) ?? -1) + 1,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = SyncStates.LocalOnly,
        };
        db.TaskLists.Add(row);
        await Save(db, ct);
        if (log != null)
        {
            await log.Record("task_list_create", $"list={row.Id:D}");
        }
        return row.Id.ToString("D");
    }

    public async Task<string> RenameList(string id, string title, CancellationToken ct)
    {
        var name = TaskListRules.Title(title);
        await using var db = await Open(ct);
        var row = await FindList(db, id, true, ct) ?? throw Missing();
        if (row.Title != name)
        {
            await RequireFreeTitle(db, name, row.Id, ct);
            var before = row.Title;
            row.Title = name;
            row.Version++;
            row.UpdatedUtc = clock.GetUtcNow();
            row.SyncState = SyncStates.AfterLocalEdit(row.ExternalId, row.SyncState);
            await Save(db, ct);
            if (log != null)
            {
                await log.Record(
                    "task_list_rename",
                    $"list={row.Id:D}",
                    new FieldChange("Name", before, name)
                );
            }
        }
        return row.Id.ToString("D");
    }

    public async Task<bool> DeleteList(
        string id,
        string? moveToListId,
        bool deleteTasks,
        CancellationToken ct
    )
    {
        await using var db = await Open(ct);
        var row = await FindList(db, id, true, ct) ?? throw Missing();
        var tasks = await db
            .Tasks.Where(task => task.UserId == UserId && task.ListId == row.Id && task.DeletedUtc == null)
            .OrderBy(task => task.Position)
            .ThenBy(task => task.Id)
            .ToArrayAsync(ct);
        if (moveToListId != null && deleteTasks)
        {
            throw TaskListRules.Invalid(
                "moveToListId",
                "Choose a destination for the tasks or delete them, not both."
            );
        }
        TaskListEntry? target = null;
        if (moveToListId != null)
        {
            target = await FindList(db, moveToListId, false, ct) ?? throw Missing();
            if (target.Id == row.Id)
            {
                throw TaskListRules.Invalid("moveToListId", "Choose another list.");
            }
        }
        if (tasks.Length > 0 && target == null && !deleteTasks)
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
        var position = target == null ? 0 : await NextPosition(db, target.Id, ct);
        foreach (var task in tasks)
        {
            var items = await ItemsOf(db, task.Id, ct);
            var before = Snapshot(task, items);
            if (target != null)
            {
                task.ListId = target.Id;
                task.Position = position;
                position += PositionStep;
            }
            else
            {
                task.DeletedUtc = now;
            }
            task.Version++;
            task.UpdatedUtc = now;
            task.SyncState = SyncStates.AfterLocalEdit(task.ExternalEtag, task.SyncState);
            Record(
                db,
                task,
                target != null ? "update" : "delete",
                operationId,
                before,
                Snapshot(task, items),
                now
            );
        }
        row.DeletedUtc = now;
        row.Version++;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.ExternalId, row.SyncState);
        await Save(db, ct);
        if (log != null)
        {
            await log.Record(
                "task_list_delete",
                $"list={row.Id:D}",
                new FieldChange("Name", row.Title, null)
            );
            await log.RecordMany(
                target == null ? "task_delete" : "task_update",
                tasks.Select(LogTarget),
                new FieldChange("List", row.Title, target?.Title)
            );
        }
        return true;
    }
}
