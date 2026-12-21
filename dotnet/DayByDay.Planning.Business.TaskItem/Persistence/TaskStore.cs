using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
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
    MemberLimits? limits = null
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

    // A list is named by its local ID, by the Google ID it was imported with, or by @default for the first list.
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
            return await query.OrderBy(row => row.Position).ThenBy(row => row.Id).FirstOrDefaultAsync(ct);
        }
        return Guid.TryParse(id, out var guid)
            ? await query.FirstOrDefaultAsync(row => row.Id == guid, ct)
            : await query.FirstOrDefaultAsync(row => row.GoogleId == id, ct);
    }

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
            : await query.FirstOrDefaultAsync(row => row.GoogleId == id, ct);
    }

    internal static ApiErrorException Missing() => new("google_task_missing", 404);

    // ---- mapping ----

    private async Task<GoogleTaskDto[]> Dtos(PlanningDbContext db, TaskEntry[] rows, CancellationToken ct)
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

    internal static GoogleTaskDto ToDto(TaskEntry row, int itemsTotal, int itemsChecked, int attachments) =>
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

    private static GoogleTaskListDto ToDto(TaskListEntry row) => new(row.Id.ToString("D"), row.Title);

    // ---- reads ----

    public async Task<GoogleTaskPageDto> List(CancellationToken ct)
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
            throw new ApiErrorException("invalid_page");
        }
        return new(true, lists, await Dtos(db, rows, ct));
    }

    private async Task<GoogleTaskListDto[]> ReadLists(PlanningDbContext db, CancellationToken ct) =>
        (
            await db
                .TaskLists.AsNoTracking()
                .Where(row => row.UserId == UserId && row.DeletedUtc == null)
                .OrderBy(row => row.Position)
                .ThenBy(row => row.Id)
                .ToArrayAsync(ct)
        )
            .Select(ToDto)
            .ToArray();

    public async Task<GoogleTaskQueryPageDto> Search(GoogleTaskQueryDto filter, CancellationToken ct)
    {
        GoogleTaskFilter.Validate(filter);
        await using var db = await Open(ct);
        var lists = await ReadLists(db, ct);
        var rows = db.Tasks.AsNoTracking().Where(row => row.UserId == UserId && row.DeletedUtc == null);
        if (filter.ListId != null)
        {
            var list = await FindList(db, filter.ListId, false, ct);
            if (list == null)
            {
                return new(true, lists, [], false, 0);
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
        if (GoogleTaskFilter.Search(filter) != null)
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
        object[] result = GoogleTaskFilter.Summary(filter)
            ? dtos.Select(task => (object)GoogleTaskFilter.ToSummary(task)).ToArray()
            : dtos.Cast<object>().ToArray();
        return new(true, lists, result, page.Length > filter.Limit, total);
    }

    public async Task<GoogleTaskDto> Get(string id, string? listId, CancellationToken ct)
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

    public Task<GoogleTaskDto> Find(string id, CancellationToken ct) => Get(id, null, ct);

    // Tasks that changed after an instant, deletions included. A deletion keeps only the fields the tombstone holds.
    public async Task<GoogleTaskChangePageDto> Changes(DateTimeOffset since, CancellationToken ct)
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
            throw new ApiErrorException("invalid_page");
        }
        return new(
            true,
            rows.Select(row => new GoogleTaskChangeDto(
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
    public async Task<GoogleTaskOccurrencePageDto> Occurrences(
        DateOnly from,
        DateOnly to,
        CancellationToken ct
    )
    {
        if (to <= from || to.DayNumber - from.DayNumber > 62)
        {
            throw new ApiErrorException("invalid_page");
        }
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
        var result = new List<GoogleTaskOccurrenceDto>();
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
                    new(
                        row.Id.ToString("D"),
                        row.Title,
                        date,
                        false,
                        row.RecurrenceRule,
                        row.WebLink,
                        row.UpdatedUtc,
                        row.ReadOnly,
                        rule.Next(first, date),
                        rule.Count != null
                    )
                );
            }
        }
        return new(
            true,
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
