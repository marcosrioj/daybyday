using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// The checklist inside a task. Every change bumps the task's version, so its etag, its history and
// changes_since all reflect it.
internal sealed partial class TaskStore
{
    private static ChecklistItemDto ToDto(TaskItemEntry row) =>
        new(
            row.Id.ToString("D"),
            row.TaskId.ToString("D"),
            row.NaturalKey,
            row.Text,
            row.Checked,
            row.CheckedUtc,
            row.Position
        );

    public async Task<ChecklistDto> Checklist(string taskId, CancellationToken ct)
    {
        await using var db = await Open(ct);
        var task = await FindTask(db, taskId, false, ct) ?? throw Missing();
        var items = await ItemsOf(db, task.Id, ct);
        return new(
            task.Id.ToString("D"),
            Etags.Of(task.Version),
            items.Length,
            items.Count(item => item.Checked),
            items.Select(ToDto).ToArray()
        );
    }

    private static string CleanText(string? text)
    {
        var value = text?.Trim() ?? "";
        return value.Length is >= 1 and <= TaskRules.MaxItemText
            ? value
            : throw TaskRules.Invalid("text", $"Use 1 to {TaskRules.MaxItemText} characters.");
    }

    private static string? CleanKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }
        var value = key.Trim();
        return value.Length <= 200 && !value.Any(char.IsControl)
            ? value
            : throw TaskRules.Invalid("key", "Use a key of at most 200 printable characters.");
    }

    // Loads the task and its items, runs one change and saves it as one new version of the task.
    private async Task<T> Mutate<T>(
        string taskId,
        string? etag,
        Func<PlanningDbContext, TaskEntry, List<TaskItemEntry>, DateTimeOffset, T> change,
        CancellationToken ct
    )
    {
        await using var db = await Open(ct);
        var task = await FindTask(db, taskId, true, ct) ?? throw Missing();
        if (task.ReadOnly)
        {
            throw new ApiErrorException("google_task_read_only");
        }
        if (etag != null && !Etags.Matches(etag, task.Version))
        {
            throw ApiErrorException.Conflict;
        }
        var items = await db
            .TaskItems.Where(item => item.UserId == UserId && item.TaskId == task.Id)
            .OrderBy(item => item.Position)
            .ThenBy(item => item.Id)
            .ToListAsync(ct);
        var before = Snapshot(task, items);
        var now = clock.GetUtcNow();
        var result = change(db, task, items, now);
        var changed = db
            .ChangeTracker.Entries<TaskItemEntry>()
            .Any(entry => entry.State != EntityState.Unchanged);
        if (changed)
        {
            task.Version++;
            task.UpdatedUtc = now;
            task.SyncState = SyncStates.AfterLocalEdit(task.GoogleId, task.SyncState);
            Record(
                db,
                task,
                "update",
                ops.Next(),
                before,
                Snapshot(task, items.Where(item => db.Entry(item).State != EntityState.Deleted)),
                now
            );
            await Save(db, ct);
            if (log != null)
            {
                var done = items.Count(item => db.Entry(item).State != EntityState.Deleted && item.Checked);
                var total = items.Count(item => db.Entry(item).State != EntityState.Deleted);
                await log.Record(
                    "task_items_update",
                    $"list={task.ListId:D} task={task.Id:D}",
                    new FieldChange("Items", null, $"{done} of {total} checked")
                );
            }
        }
        return result;
    }

    public Task<string> AddItem(
        string taskId,
        string? etag,
        ChecklistItemCreateRequestDto request,
        CancellationToken ct
    ) =>
        Mutate(
            taskId,
            etag,
            (db, task, items, now) =>
            {
                if (items.Count >= TaskRules.MaxItems)
                {
                    throw TaskRules.Invalid("items", $"A task holds at most {TaskRules.MaxItems} items.");
                }
                var key = CleanKey(request.Key);
                if (key != null && items.Any(item => item.NaturalKey == key))
                {
                    throw ApiErrorException.Conflict;
                }
                var position = Math.Clamp(request.Position ?? items.Count, 0, items.Count);
                foreach (var item in items.Where(item => item.Position >= position))
                {
                    item.Position++;
                    item.Version++;
                    item.UpdatedUtc = now;
                }
                var row = NewItem(task, CleanText(request.Text), key, request.Checked, position, now);
                db.TaskItems.Add(row);
                items.Add(row);
                return row.Id.ToString("D");
            },
            ct
        );

    private TaskItemEntry NewItem(
        TaskEntry task,
        string text,
        string? key,
        bool done,
        int position,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            TaskId = task.Id,
            NaturalKey = key,
            Text = text,
            Checked = done,
            CheckedUtc = done ? now : null,
            Position = position,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };

    public Task<bool> UpdateItem(
        string taskId,
        string itemId,
        ChecklistItemUpdateRequestDto request,
        CancellationToken ct
    ) =>
        Mutate(
            taskId,
            null,
            (db, task, items, now) =>
            {
                var item = Find(items, itemId);
                if (request.Text != null)
                {
                    item.Text = CleanText(request.Text);
                }
                if (request.Checked is { } done && done != item.Checked)
                {
                    item.Checked = done;
                    item.CheckedUtc = done ? now : null;
                }
                if (request.Position is { } position && position != item.Position)
                {
                    var target = Math.Clamp(position, 0, items.Count - 1);
                    items.Remove(item);
                    items.Insert(target, item);
                    for (var index = 0; index < items.Count; index++)
                    {
                        items[index].Position = index;
                        items[index].UpdatedUtc = now;
                    }
                }
                item.Version++;
                item.UpdatedUtc = now;
                return true;
            },
            ct
        );

    public Task<bool> DeleteItem(string taskId, string itemId, CancellationToken ct) =>
        Mutate(
            taskId,
            null,
            (db, task, items, now) =>
            {
                var item = Find(items, itemId);
                db.TaskItems.Remove(item);
                items.Remove(item);
                for (var index = 0; index < items.Count; index++)
                {
                    if (items[index].Position != index)
                    {
                        items[index].Position = index;
                        items[index].Version++;
                        items[index].UpdatedUtc = now;
                    }
                }
                return true;
            },
            ct
        );

    // Finds each item by its key. New keys are added with the checked state given. An existing item takes the
    // new text and keeps whatever checked state the user gave it. Returns "created", "updated" or "unchanged".
    public Task<string[]> UpsertItems(
        string taskId,
        string? etag,
        ChecklistItemUpsertDto[] upserts,
        CancellationToken ct
    ) =>
        Mutate(
            taskId,
            etag,
            (db, task, items, now) =>
            {
                var outcomes = new List<string>();
                foreach (var upsert in upserts)
                {
                    var key = CleanKey(upsert?.Key)
                        ?? throw TaskRules.Invalid("key", "Each item needs a key.");
                    var text = CleanText(upsert!.Text);
                    var existing = items.FirstOrDefault(item => item.NaturalKey == key);
                    if (existing == null)
                    {
                        if (items.Count >= TaskRules.MaxItems)
                        {
                            throw TaskRules.Invalid(
                                "items",
                                $"A task holds at most {TaskRules.MaxItems} items."
                            );
                        }
                        var row = NewItem(task, text, key, upsert.Checked, items.Count, now);
                        db.TaskItems.Add(row);
                        items.Add(row);
                        outcomes.Add($"created:{row.Id:D}");
                    }
                    else if (existing.Text != text)
                    {
                        existing.Text = text;
                        existing.Version++;
                        existing.UpdatedUtc = now;
                        outcomes.Add($"updated:{existing.Id:D}");
                    }
                    else
                    {
                        outcomes.Add($"unchanged:{existing.Id:D}");
                    }
                }
                return outcomes.ToArray();
            },
            ct
        );

    private static TaskItemEntry Find(List<TaskItemEntry> items, string id) =>
        Guid.TryParse(id, out var guid) && items.FirstOrDefault(item => item.Id == guid) is { } found
            ? found
            : throw new ApiErrorException("checklist_item_missing", 404);
}
