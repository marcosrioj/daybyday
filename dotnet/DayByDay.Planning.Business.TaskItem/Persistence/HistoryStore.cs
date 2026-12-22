using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// The history of tasks and events, and the undo of one operation, which may span a whole batch.
internal sealed class HistoryStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    IHttpContextAccessor http,
    IChangeLog? log = null
)
{
    private Guid UserId => user.UserId;

    private static string Kind(string? kind) =>
        kind is "task" or "event" ? kind : throw TaskFilter.Invalid("kind", "Use task, event or question.");

    private static Guid RecordId(string id)
    {
        if (EventRulesKey(id, out var series))
        {
            return series;
        }
        return Guid.TryParse(id, out var guid)
            ? guid
            : throw TaskFilter.Invalid("recordId", "Use the ID of a task, an event or an occurrence.");
    }

    private static bool EventRulesKey(string id, out Guid series) =>
        EventRules.TryOccurrence(id, out series, out _, out _);

    public async Task<RecordVersionPageDto> List(
        string kind,
        string? recordId,
        int offset,
        int limit,
        CancellationToken ct
    )
    {
        TaskFilter.Page(offset, limit);
        kind = Kind(kind);
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = db.RecordVersions.AsNoTracking().Where(row => row.UserId == UserId && row.Kind == kind);
        if (!string.IsNullOrEmpty(recordId))
        {
            var id = Guid.TryParseExact(recordId, "N", out var compact) ? compact : RecordId(recordId);
            rows = rows.Where(row => row.RecordId == id);
        }
        var page = await rows.OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.RecordVersion)
            .ThenBy(row => row.Id)
            .Skip(offset)
            .Take(limit + 1)
            .ToArrayAsync(ct);
        return new(
            page.Take(limit)
                .Select(row => new RecordVersionDto(
                    row.Id.ToString("D"),
                    row.Kind,
                    row.RecordId.ToString("D"),
                    row.RecordVersion,
                    row.Operation,
                    row.OperationId.ToString("D"),
                    row.Source,
                    row.CreatedUtc,
                    row.UndoneUtc != null,
                    PlanningHistory.ChangedFields(row.BeforeJson, row.AfterJson),
                    row.Agent
                ))
                .ToArray(),
            page.Length > limit
        );
    }

    public async Task<string[]> OperationRecords(Guid operationId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return (
            await db
                .RecordVersions.AsNoTracking()
                .Where(row => row.UserId == UserId && row.OperationId == operationId)
                .OrderBy(row => row.CreatedUtc)
                .ThenBy(row => row.RecordVersion)
                .Select(row => row.Kind + ":" + row.RecordId)
                .ToArrayAsync(ct)
        )
            .Select(item => item.Replace(':', ' ').Split(' ')[1])
            .Distinct()
            .ToArray();
    }

    // Reverses one operation as a whole. A record changed since the operation makes the undo fail untouched.
    public async Task<Guid> Undo(string? kind, string? recordId, Guid? operationId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var open = db.RecordVersions.Where(row => row.UserId == UserId && row.UndoneUtc == null);
        Guid operation;
        if (operationId is { } named)
        {
            operation = named;
        }
        else
        {
            if (kind != null)
            {
                var wanted = Kind(kind);
                open = open.Where(row => row.Kind == wanted);
            }
            if (!string.IsNullOrEmpty(recordId))
            {
                var id = Guid.TryParseExact(recordId, "N", out var compact) ? compact : RecordId(recordId);
                open = open.Where(row => row.RecordId == id);
            }
            var latest = await open.OrderByDescending(row => row.CreatedUtc)
                .ThenByDescending(row => row.RecordVersion)
                .FirstOrDefaultAsync(ct);
            operation = latest?.OperationId ?? throw new ApiErrorException("nothing_to_undo", 404);
        }
        var steps = await db
            .RecordVersions.Where(row =>
                row.UserId == UserId && row.UndoneUtc == null && row.OperationId == operation
            )
            .OrderByDescending(row => row.RecordVersion)
            .ThenByDescending(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        if (steps.Length == 0)
        {
            throw new ApiErrorException("nothing_to_undo", 404);
        }
        var now = clock.GetUtcNow();
        var next = Guid.NewGuid();
        var source = WriteSource.Of(http);
        var stale = new List<string>();
        // A batch can change one record more than once. Its last step there, which comes first, is what it left behind.
        foreach (var step in steps.DistinctBy(step => (step.Kind, step.RecordId)))
        {
            var current =
                step.Kind == "task"
                    ? await db
                        .Tasks.Where(row => row.UserId == UserId && row.Id == step.RecordId)
                        .Select(row => (int?)row.Version)
                        .FirstOrDefaultAsync(ct)
                    : await db
                        .Events.Where(row => row.UserId == UserId && row.Id == step.RecordId)
                        .Select(row => (int?)row.Version)
                        .FirstOrDefaultAsync(ct);
            if (current != step.RecordVersion && !await InTheStateTheStepLeft(db, step, ct))
            {
                stale.Add(step.RecordId.ToString("D"));
            }
        }
        if (stale.Count > 0)
        {
            throw new ApiErrorException("revision_conflict", 409)
            {
                Details = new Dictionary<string, object?> { ["changedSince"] = stale.ToArray() },
            };
        }
        var restored = new Dictionary<(string, Guid), string>();
        foreach (var step in steps)
        {
            restored[(step.Kind, step.RecordId)] =
                step.Kind == "task"
                    ? await RestoreTask(db, step, now, next, source, ct)
                    : await RestoreEvent(db, step, now, next, source, ct);
            step.UndoneUtc = now;
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ApiErrorException.Conflict;
        }
        if (log != null)
        {
            await log.RecordMany("undo_last", restored.Values, UndoneChange.Of(steps.Length, restored.Count));
        }
        return next;
    }

    // A record changed and then changed back, such as by undoing a later edit, is in the state the step left it.
    private async Task<bool> InTheStateTheStepLeft(
        PlanningDbContext db,
        RecordVersionEntry step,
        CancellationToken ct
    )
    {
        if (step.Kind == "task")
        {
            var task = await db
                .Tasks.AsNoTracking()
                .FirstOrDefaultAsync(row => row.UserId == UserId && row.Id == step.RecordId, ct);
            if (task == null)
            {
                return false;
            }
            var items = await db
                .TaskItems.AsNoTracking()
                .Where(row => row.UserId == UserId && row.TaskId == task.Id)
                .ToListAsync(ct);
            return PlanningHistory.SameContent(TaskStore.Snapshot(task, items), step.AfterJson);
        }
        var row = await db
            .Events.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == step.RecordId, ct);
        return row != null && PlanningHistory.SameContent(EventStore.Snapshot(row), step.AfterJson);
    }

    // Each restore answers the name of the record in the activity log.
    private async Task<string> RestoreTask(
        PlanningDbContext db,
        RecordVersionEntry step,
        DateTimeOffset now,
        Guid operation,
        string source,
        CancellationToken ct
    )
    {
        var task = await db.Tasks.FirstAsync(row => row.UserId == UserId && row.Id == step.RecordId, ct);
        var items = await db
            .TaskItems.Where(row => row.UserId == UserId && row.TaskId == task.Id)
            .ToListAsync(ct);
        var before = TaskStore.Snapshot(task, items);
        var version = task.Version + 1;
        if (step.BeforeJson == null)
        {
            task.DeletedUtc = now;
        }
        else
        {
            var restored = JsonSerializer.Deserialize<TaskEntry>(step.BeforeJson, PlanningJson.Options)!;
            PlanningHistory.Restore(db.Entry(task), restored);
            var wanted = JsonNode
                .Parse(step.BeforeJson)!["items"]
                ?.Deserialize<List<TaskItemEntry>>(PlanningJson.Options)
                ?? [];
            foreach (var item in items.Where(item => wanted.All(other => other.Id != item.Id)))
            {
                db.TaskItems.Remove(item);
            }
            foreach (var item in wanted)
            {
                item.UserId = UserId;
                var existing = items.FirstOrDefault(other => other.Id == item.Id);
                if (existing != null)
                {
                    db.Entry(existing).CurrentValues.SetValues(item);
                }
                else
                {
                    db.TaskItems.Add(item);
                }
            }
        }
        task.Version = version;
        task.UpdatedUtc = now;
        task.SyncState = SyncStates.AfterLocalEdit(task.ExternalEtag, task.SyncState);
        var after = TaskStore.Snapshot(
            task,
            step.BeforeJson == null
                ? items
                : (
                    JsonNode
                        .Parse(step.BeforeJson)!["items"]
                        ?.Deserialize<List<TaskItemEntry>>(PlanningJson.Options)
                    ?? []
                )
        );
        PlanningHistory.Add(
            db,
            UserId,
            PlanningHistory.Task,
            task.Id,
            version,
            "undo",
            operation,
            source,
            before,
            after,
            now,
            user.Agent
        );
        return TaskStore.LogTarget(task);
    }

    private async Task<string> RestoreEvent(
        PlanningDbContext db,
        RecordVersionEntry step,
        DateTimeOffset now,
        Guid operation,
        string source,
        CancellationToken ct
    )
    {
        var row = await db.Events.FirstAsync(item => item.UserId == UserId && item.Id == step.RecordId, ct);
        var before = EventStore.Snapshot(row);
        var version = row.Version + 1;
        if (step.BeforeJson == null)
        {
            row.DeletedUtc = now;
        }
        else
        {
            PlanningHistory.Restore(
                db.Entry(row),
                JsonSerializer.Deserialize<EventEntry>(step.BeforeJson, PlanningJson.Options)!
            );
        }
        row.Version = version;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
        PlanningHistory.Add(
            db,
            UserId,
            PlanningHistory.Event,
            row.Id,
            version,
            "undo",
            operation,
            source,
            before,
            EventStore.Snapshot(row),
            now,
            user.Agent
        );
        return EventStore.LogTarget(row);
    }
}
