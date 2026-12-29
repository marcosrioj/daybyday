using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// What the handlers of tasks share: finding a list or a task of the current user, mapping a row and the history step that
// every write adds. It decides nothing. The flow of an action is in its handler.
internal sealed class TaskStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    IHttpContextAccessor http
)
{
    // The web app loads every task in one request and filters in the browser. Measured on PostgreSQL 19 with
    // synthetic data, 20,000 tasks took 102 ms and 10.5 MiB of JSON and 50,000 took 252 ms and 26 MiB, and Chromium
    // showed the list within 0.6 s. The limit sits at the largest size measured so far.
    internal const int MaxTasks = 50_000;
    internal const long PositionStep = 1024;

    public Guid UserId => user.UserId;

    // The channel of a new task: web, mcp, mail, sms or system.
    public string Source => user.Source ?? WriteSource.Of(http);

    public async Task<PlanningDbContext> Open(CancellationToken ct) => await factory.CreateDbContextAsync(ct);

    // ---- lookups ----

    // A list is named by its local ID, by the ID it has at its provider, or by @default for the first list.
    public async Task<TaskListEntry?> FindList(
        PlanningDbContext db,
        string? id,
        bool tracked,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }
        var lists = tracked ? db.TaskLists : db.TaskLists.AsNoTracking();
        var query = lists.Where(row => row.UserId == UserId && row.DeletedUtc == null);
        if (id == "@default")
        {
            return await InOrder(query).FirstOrDefaultAsync(ct);
        }
        return Guid.TryParse(id, out var guid)
            ? await query.FirstOrDefaultAsync(row => row.Id == guid, ct)
            : await query.FirstOrDefaultAsync(row => row.ExternalId == id, ct);
    }

    // A sync can bring a list to the position of one that is here. The older one stays before it.
    private static IQueryable<TaskListEntry> InOrder(IQueryable<TaskListEntry> lists) =>
        lists.OrderBy(row => row.Position).ThenBy(row => row.CreatedUtc).ThenBy(row => row.Id);

    public async Task<TaskEntry?> FindTask(
        PlanningDbContext db,
        string? id,
        bool tracked,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 256)
        {
            return null;
        }
        var tasks = tracked ? db.Tasks : db.Tasks.AsNoTracking();
        var query = tasks.Where(row => row.UserId == UserId && row.DeletedUtc == null);
        return Guid.TryParse(id, out var guid)
            ? await query.FirstOrDefaultAsync(row => row.Id == guid, ct)
            : await query.FirstOrDefaultAsync(row => row.ExternalId == id, ct);
    }

    public Task<TaskItemEntry[]> Items(PlanningDbContext db, Guid taskId, CancellationToken ct) =>
        db
            .TaskItems.AsNoTracking()
            .Where(item => item.UserId == UserId && item.TaskId == taskId)
            .OrderBy(item => item.Position)
            .ThenBy(item => item.Id)
            .ToArrayAsync(ct);

    public Task<TaskEntry[]> Subtasks(PlanningDbContext db, Guid parentId, CancellationToken ct) =>
        db
            .Tasks.Where(child =>
                child.UserId == UserId && child.ParentId == parentId && child.DeletedUtc == null
            )
            .ToArrayAsync(ct);

    public async Task<long> NextPosition(PlanningDbContext db, Guid listId, CancellationToken ct) =>
        (
            await db
                .Tasks.Where(row => row.UserId == UserId && row.ListId == listId)
                .MaxAsync(row => (long?)row.Position, ct)
            ?? 0
        ) + PositionStep;

    public async Task<bool> TitleTaken(PlanningDbContext db, string title, Guid? self, CancellationToken ct)
    {
        var lower = title.ToLowerInvariant();
        return await db.TaskLists.AnyAsync(
            row =>
                row.UserId == UserId
                && row.DeletedUtc == null
                && row.Id != self
                && row.Title.ToLower() == lower,
            ct
        );
    }

    internal static ApiErrorException Missing() => new("task_missing", 404);

    // ---- mapping ----

    public async Task<TaskDto[]> Dtos(PlanningDbContext db, TaskEntry[] rows, CancellationToken ct)
    {
        if (rows.Length == 0)
        {
            return [];
        }
        var ids = rows.Select(row => row.Id).ToArray();
        var items = await db
            .TaskItems.AsNoTracking()
            .Where(item => item.UserId == UserId && ids.Contains(item.TaskId))
            .GroupBy(item => item.TaskId)
            .Select(group => new
            {
                group.Key,
                Total = group.Count(),
                Checked = group.Count(item => item.Checked),
            })
            .ToDictionaryAsync(group => group.Key, ct);
        var files = await db
            .Attachments.AsNoTracking()
            .Where(file => file.UserId == UserId && file.OwnerKind == "task" && ids.Contains(file.OwnerId))
            .GroupBy(file => file.OwnerId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, ct);
        return rows.Select(row =>
            {
                items.TryGetValue(row.Id, out var counts);
                return ToDto(row, counts?.Total ?? 0, counts?.Checked ?? 0, files.GetValueOrDefault(row.Id));
            })
            .ToArray();
    }

    internal static TaskDto ToDto(TaskEntry row, int itemsTotal, int itemsChecked, int attachments) =>
        new(
            row.Id.ToString("D"),
            Etags.Of(row.Version),
            row.ListId.ToString("D"),
            row.Title,
            row.Description,
            row.DueDate,
            row.Completed,
            row.ReadOnly,
            row.ParentId?.ToString("D"),
            row.Deadline,
            row.WebLink,
            row.UpdatedUtc,
            row.CompletedUtc,
            PlanningJson.Links(row.LinksJson),
            row.Priority,
            row.EstimateMinutes,
            PlanningJson.TaskReminders(row.RemindersJson),
            itemsTotal,
            itemsChecked,
            attachments,
            row.RecurrenceRule,
            row.SyncState,
            row.LastSyncedUtc,
            row.CreatedUtc
        );

    internal static TaskListDto ToDto(TaskListEntry row) => new(row.Id.ToString("D"), row.Title);

    public async Task<TaskListDto[]> Lists(PlanningDbContext db, CancellationToken ct) =>
        (
            await InOrder(
                    db.TaskLists.AsNoTracking().Where(row => row.UserId == UserId && row.DeletedUtc == null)
                )
                .ToArrayAsync(ct)
        )
            .Select(ToDto)
            .ToArray();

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

    internal static ChecklistDto ToDto(TaskEntry task, IEnumerable<TaskItemEntry> items)
    {
        var rows = items.OrderBy(item => item.Position).ThenBy(item => item.Id).Select(ToDto).ToArray();
        return new(
            task.Id.ToString("D"),
            Etags.Of(task.Version),
            rows.Length,
            rows.Count(item => item.Checked),
            rows
        );
    }

    // ---- history ----

    // The state a history step keeps, which is what an undo needs.
    internal static string Snapshot(TaskEntry row, IEnumerable<TaskItemEntry> items)
    {
        var node = JsonSerializer.SerializeToNode(row, PlanningJson.Options)!.AsObject();
        node["items"] = JsonSerializer.SerializeToNode(
            items.OrderBy(item => item.Position).ThenBy(item => item.Id).ToArray(),
            PlanningJson.Options
        );
        return node.ToJsonString();
    }

    // The name of a task in the activity log.
    internal static string LogTarget(TaskEntry row) => $"list={row.ListId:D} task={row.Id:D}";

    public void Record(
        PlanningDbContext db,
        TaskEntry row,
        string operation,
        Guid operationId,
        string? before,
        string after,
        DateTimeOffset now
    ) =>
        PlanningHistory.Add(
            db,
            UserId,
            PlanningHistory.Task,
            row.Id,
            row.Version,
            operation,
            operationId,
            Source,
            before,
            after,
            now,
            user.Agent
        );
}
