using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.Configurations;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Reads and writes tasks in the local database. Every query filters by the current user.
internal sealed partial class TaskStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    IHttpContextAccessor http,
    OperationContext ops,
    IChangeLog? log = null,
    UserLimits? limits = null
)
{
    // The web app loads every task in one request and filters in the browser. Measured on PostgreSQL 19 with
    // synthetic data, 20,000 tasks took 102 ms and 10.5 MiB of JSON and 50,000 took 252 ms and 26 MiB, and Chromium
    // showed the list within 0.6 s. The limit sits at the largest size measured so far.
    internal const int MaxTasks = 50_000;
    internal const int MaxPage = 100;

    private Guid UserId => user.UserId;

    public async Task<PlanningDbContext> Open(CancellationToken ct) => await factory.CreateDbContextAsync(ct);

    // ---- ids ----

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

    internal static ApiErrorException Missing() => new("task_missing", 404);

    // ---- mapping ----

    private async Task<TaskDto[]> Dtos(PlanningDbContext db, TaskEntry[] rows, CancellationToken ct)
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

    private static TaskListDto ToDto(TaskListEntry row) => new(row.Id.ToString("D"), row.Title);

    // ---- reads ----

    public async Task<TaskPageDto> List(CancellationToken ct)
    {
        await using var db = await Open(ct);
        var lists = await ReadLists(db, ct);
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row => row.UserId == UserId && row.DeletedUtc == null)
            .OrderBy(row =>
                db.TaskLists.Where(list => list.Id == row.ListId).Select(list => list.Position).First()
            )
            .ThenBy(row => row.Position)
            .ThenBy(row => row.Id)
            .Take(MaxTasks + 1)
            .ToArrayAsync(ct);
        if (rows.Length > MaxTasks)
        {
            throw ApiErrorException.Rejected(
                "invalid_page",
                "limit",
                $"There are more than {MaxTasks} tasks. Read them in pages with the task search."
            );
        }
        return new(lists, await Dtos(db, rows, ct));
    }

    private async Task<TaskListDto[]> ReadLists(PlanningDbContext db, CancellationToken ct) =>
        (
            await InOrder(
                    db.TaskLists.AsNoTracking().Where(row => row.UserId == UserId && row.DeletedUtc == null)
                )
                .ToArrayAsync(ct)
        )
            .Select(ToDto)
            .ToArray();

    public async Task<TaskQueryPageDto> Search(TaskQueryDto filter, CancellationToken ct)
    {
        TaskFilter.Validate(filter);
        await using var db = await Open(ct);
        var lists = await ReadLists(db, ct);
        var rows = db.Tasks.AsNoTracking().Where(row => row.UserId == UserId && row.DeletedUtc == null);
        if (filter.ListId != null)
        {
            var list = await FindList(db, filter.ListId, false, ct);
            if (list == null)
            {
                return new(lists, [], false, 0);
            }
            var listId = list.Id;
            rows = rows.Where(row => row.ListId == listId);
        }
        if (filter.Status is "open")
        {
            rows = rows.Where(row => !row.Completed);
        }
        else if (filter.Status is "completed")
        {
            rows = rows.Where(row => row.Completed);
        }
        if (filter.DueFrom != null || filter.DueTo != null)
        {
            var from = filter.DueFrom ?? DateOnly.MinValue;
            var to = filter.DueTo ?? DateOnly.MaxValue;
            rows = rows.Where(row => row.DueDate != null && row.DueDate >= from && row.DueDate <= to);
        }
        if (filter.DeadlineFrom != null || filter.DeadlineTo != null)
        {
            var from = filter.DeadlineFrom ?? DateOnly.MinValue;
            var to = filter.DeadlineTo ?? DateOnly.MaxValue;
            rows = rows.Where(row => row.Deadline != null && row.Deadline >= from && row.Deadline <= to);
        }
        if (TaskFilter.Search(filter) != null)
        {
            var term = AccentFolding.Pattern(AccentFolding.Fold(filter.Search!.Trim()));
            const string collation = "pg_unicode_fast";
            rows = rows.Where(row =>
                EF.Functions.ILike(
                    EF.Functions.Collate(EF.Property<string>(row, TaskSearch.Title), collation),
                    term,
                    "!"
                )
                || EF.Functions.ILike(
                    EF.Functions.Collate(EF.Property<string>(row, TaskSearch.Description), collation),
                    term,
                    "!"
                )
            );
        }
        var total = await rows.CountAsync(ct);
        var page = await rows.OrderBy(row =>
                db.TaskLists.Where(list => list.Id == row.ListId).Select(list => list.Position).First()
            )
            .ThenBy(row => row.Position)
            .ThenBy(row => row.Id)
            .Skip(filter.Offset)
            .Take(filter.Limit + 1)
            .ToArrayAsync(ct);
        var visible = page.Take(filter.Limit).ToArray();
        var dtos = await Dtos(db, visible, ct);
        object[] result = TaskFilter.Summary(filter)
            ? dtos.Select(task => (object)TaskFilter.ToSummary(task)).ToArray()
            : dtos.Cast<object>().ToArray();
        return new(lists, result, page.Length > filter.Limit, total);
    }

    public async Task<TaskDto> Get(string id, string? listId, CancellationToken ct)
    {
        await using var db = await Open(ct);
        var row = await FindTask(db, id, false, ct) ?? throw Missing();
        if (!string.IsNullOrEmpty(listId))
        {
            var list = await FindList(db, listId, false, ct);
            if (list == null || list.Id != row.ListId)
            {
                throw Missing();
            }
        }
        return (await Dtos(db, [row], ct))[0];
    }

    public Task<TaskDto> Find(string id, CancellationToken ct) => Get(id, null, ct);

    // Tasks that changed after an instant, deletions included. A deletion keeps only the fields the tombstone holds.
    public async Task<TaskChangePageDto> Changes(DateTimeOffset since, CancellationToken ct)
    {
        await using var db = await Open(ct);
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row => row.UserId == UserId && row.UpdatedUtc >= since)
            .OrderBy(row => row.UpdatedUtc)
            .ThenBy(row => row.Id)
            .Select(row => new
            {
                row.Id,
                row.ListId,
                row.Title,
                row.Completed,
                row.DeletedUtc,
                row.UpdatedUtc,
                row.CompletedUtc,
                row.CreatedUtc,
            })
            .Take(MaxTasks + 1)
            .ToArrayAsync(ct);
        if (rows.Length > MaxTasks)
        {
            throw ApiErrorException.Rejected(
                "invalid_page",
                "since",
                $"More than {MaxTasks} tasks changed since then. Start again from now."
            );
        }
        return new(
            rows.Select(row => new TaskChangeDto(
                    row.Id.ToString("D"),
                    row.ListId.ToString("D"),
                    row.Title,
                    row.Completed,
                    row.DeletedUtc != null,
                    row.UpdatedUtc,
                    row.CompletedUtc,
                    row.CreatedUtc
                ))
                .ToArray()
        );
    }

    // A repeating task shows the dates its rule gives from the open task's scheduled date.
    public async Task<TaskOccurrencePageDto> Occurrences(DateOnly from, DateOnly to, CancellationToken ct)
    {
        EventRules.Range(from, to);
        await using var db = await Open(ct);
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.DeletedUtc == null
                && !row.Completed
                && row.RecurrenceRule != null
                && row.DueDate != null
                && row.DueDate < to
            )
            .OrderBy(row => row.DueDate)
            .ThenBy(row => row.Id)
            .Take(MaxTasks)
            .ToArrayAsync(ct);
        var result = new List<TaskOccurrenceDto>();
        foreach (var row in rows)
        {
            if (RecurrenceRule.TryParse(row.RecurrenceRule) is not { } rule)
            {
                continue;
            }
            var first = row.DueDate!.Value;
            foreach (var date in rule.Dates(first, from, to))
            {
                result.Add(
                    new(row.Id.ToString("D"), row.ListId.ToString("D"), row.Title, date, row.RecurrenceRule!)
                );
            }
        }
        return new(
            result
                .OrderBy(item => item.ScheduledDate)
                .ThenBy(item => item.Title, StringComparer.Ordinal)
                .ToArray()
        );
    }

    // ---- snapshots for history and undo ----

    internal static string Snapshot(TaskEntry row, IEnumerable<TaskItemEntry> items)
    {
        var node = JsonSerializer.SerializeToNode(row, PlanningJson.Options)!.AsObject();
        node["items"] = JsonSerializer.SerializeToNode(
            items.OrderBy(item => item.Position).ThenBy(item => item.Id).ToArray(),
            PlanningJson.Options
        );
        return node.ToJsonString();
    }
}
