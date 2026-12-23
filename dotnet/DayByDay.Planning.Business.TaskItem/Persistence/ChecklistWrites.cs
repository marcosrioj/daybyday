using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Loads and saves the checklist inside a task for the handlers that change it. Every change saves a new version of the
// task, so its etag, its history and changes_since all reflect it.
internal sealed class ChecklistWrites(
    TaskStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null
)
{
    // A task and its items in order, open for one change.
    internal sealed record Open(
        PlanningDbContext Db,
        TaskEntry Task,
        List<TaskItemEntry> Items,
        string Before,
        DateTimeOffset Now
    ) : IAsyncDisposable
    {
        public TaskItemEntry Find(string id) =>
            Guid.TryParse(id, out var guid) && Items.FirstOrDefault(item => item.Id == guid) is { } found
                ? found
                : throw new ApiErrorException("checklist_item_missing", 404);

        public TaskItemEntry Add(string text, string? key, bool done, int position)
        {
            var row = new TaskItemEntry
            {
                Id = Guid.NewGuid(),
                UserId = Task.UserId,
                TaskId = Task.Id,
                NaturalKey = key,
                Text = text,
                Checked = done,
                CheckedUtc = done ? Now : null,
                Position = position,
                Version = 1,
                CreatedUtc = Now,
                UpdatedUtc = Now,
            };
            Db.TaskItems.Add(row);
            Items.Add(row);
            return row;
        }

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    public async Task<Open> Begin(string taskId, string? etag, CancellationToken ct)
    {
        var db = await store.Open(ct);
        try
        {
            var task = await store.FindTask(db, taskId, true, ct) ?? throw TaskStore.Missing();
            if (task.ReadOnly)
            {
                throw new ApiErrorException("task_read_only");
            }
            if (etag != null && !Etags.Matches(etag, task.Version))
            {
                throw ApiErrorException.Conflict;
            }
            var items = await db
                .TaskItems.Where(item => item.UserId == store.UserId && item.TaskId == task.Id)
                .OrderBy(item => item.Position)
                .ThenBy(item => item.Id)
                .ToListAsync(ct);
            return new(db, task, items, TaskStore.Snapshot(task, items), clock.GetUtcNow());
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    // Saves one new version of the task, or nothing when no item changed. Answers the checklist as it is now.
    public async Task<ChecklistDto> Save(Open open, CancellationToken ct)
    {
        var (db, task, items, before, now) = open;
        if (db.ChangeTracker.Entries<TaskItemEntry>().Any(entry => entry.State != EntityState.Unchanged))
        {
            task.Version++;
            task.UpdatedUtc = now;
            task.SyncState = SyncStates.AfterLocalEdit(task.ExternalEtag, task.SyncState);
            store.Record(db, task, "update", ops.Next(), before, TaskStore.Snapshot(task, items), now);
            await PlanningWrites.Save(db, ct);
            if (log != null)
            {
                await log.Record(
                    "task_items_update",
                    TaskStore.LogTarget(task),
                    new FieldChange(
                        "Items",
                        null,
                        $"{items.Count(item => item.Checked)} of {items.Count} checked"
                    )
                );
            }
        }
        return TaskStore.ToDto(task, items);
    }
}
