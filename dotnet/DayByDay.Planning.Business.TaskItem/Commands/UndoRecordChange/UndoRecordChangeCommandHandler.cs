using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.UndoRecordChange;

// Reverses one operation as a whole, which may be a batch. A record that changed since the operation makes the undo fail
// and leaves everything as it is. The undo is a step of the history too, so undoing it redoes the change.
internal sealed class UndoRecordChangeCommandHandler(
    TaskStore tasks,
    EventStore events,
    TimeProvider clock,
    IQuestionHistorySource? questions = null,
    IChangeLog? log = null
) : IRequestHandler<UndoRecordChangeCommand, UndoResultDto>
{
    private Guid UserId => tasks.UserId;

    public async Task<UndoResultDto> Handle(UndoRecordChangeCommand command, CancellationToken ct)
    {
        if (command.Kind == HistoryRules.Question)
        {
            return await HistoryRules.Questions(questions).Undo(command.RecordId, command.Operation, ct);
        }
        var named = HistoryRules.Operation(command.Operation);
        await using var db = await tasks.Open(ct);
        var operation = named ?? await Latest(db, command, ct);
        var steps = await db
            .RecordVersions.Where(row =>
                row.UserId == UserId && row.UndoneUtc == null && row.OperationId == operation
            )
            .OrderByDescending(row => row.RecordVersion)
            .ThenByDescending(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        if (steps.Length == 0)
        {
            throw NothingToUndo();
        }
        await RequireUnchanged(db, steps, ct);
        var now = clock.GetUtcNow();
        var next = Guid.NewGuid();
        var restored = new Dictionary<(string Kind, Guid Id), string>();
        foreach (var step in steps)
        {
            restored[(step.Kind, step.RecordId)] =
                step.Kind == PlanningHistory.Task
                    ? await RestoreTask(db, step, now, next, ct)
                    : await RestoreEvent(db, step, now, next, ct);
            step.UndoneUtc = now;
        }
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            await log.RecordMany("undo_last", restored.Values, UndoneChange.Of(steps.Length, restored.Count));
        }
        return new(next.ToString("D"), restored.Keys.Select(key => key.Id.ToString("D")).ToArray());
    }

    private static ApiErrorException NothingToUndo() => new("nothing_to_undo", 404);

    private async Task<Guid> Latest(
        PlanningDbContext db,
        UndoRecordChangeCommand command,
        CancellationToken ct
    )
    {
        var open = db
            .RecordVersions.AsNoTracking()
            .Where(row => row.UserId == UserId && row.UndoneUtc == null);
        if (command.Kind != null)
        {
            var kind = HistoryRules.Kind(command.Kind);
            open = open.Where(row => row.Kind == kind);
        }
        if (!string.IsNullOrEmpty(command.RecordId))
        {
            var id = HistoryRules.Record(command.RecordId);
            open = open.Where(row => row.RecordId == id);
        }
        var latest = await open.OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.RecordVersion)
            .FirstOrDefaultAsync(ct);
        return latest?.OperationId ?? throw NothingToUndo();
    }

    // A batch can change one record more than once. Its last step there, which comes first, is what it left behind.
    private async Task RequireUnchanged(
        PlanningDbContext db,
        RecordVersionEntry[] steps,
        CancellationToken ct
    )
    {
        var stale = new List<string>();
        foreach (var step in steps.DistinctBy(step => (step.Kind, step.RecordId)))
        {
            var current =
                step.Kind == PlanningHistory.Task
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
    }

    // A record changed and then changed back, such as by undoing a later edit, is in the state the step left it.
    private async Task<bool> InTheStateTheStepLeft(
        PlanningDbContext db,
        RecordVersionEntry step,
        CancellationToken ct
    )
    {
        if (step.Kind == PlanningHistory.Task)
        {
            var task = await db
                .Tasks.AsNoTracking()
                .FirstOrDefaultAsync(row => row.UserId == UserId && row.Id == step.RecordId, ct);
            return task != null
                && PlanningHistory.SameContent(
                    TaskStore.Snapshot(task, await tasks.Items(db, task.Id, ct)),
                    step.AfterJson
                );
        }
        var row = await db
            .Events.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == step.RecordId, ct);
        return row != null && PlanningHistory.SameContent(EventStore.Snapshot(row), step.AfterJson);
    }

    // Each restore answers the name of the record in the activity log. A step without a state before it created the
    // record, so undoing it deletes the record. A changed date of a series that a provider holds takes the fields of its
    // series again instead, because deleting its copy there would cancel the date.
    private async Task<string> RestoreTask(
        PlanningDbContext db,
        RecordVersionEntry step,
        DateTimeOffset now,
        Guid operation,
        CancellationToken ct
    )
    {
        var task = await db.Tasks.FirstAsync(row => row.UserId == UserId && row.Id == step.RecordId, ct);
        var items = await db
            .TaskItems.Where(row => row.UserId == UserId && row.TaskId == task.Id)
            .ToListAsync(ct);
        var before = TaskStore.Snapshot(task, items);
        var version = task.Version + 1;
        var after = items;
        if (step.BeforeJson == null)
        {
            task.DeletedUtc = now;
        }
        else
        {
            PlanningHistory.Restore(
                db.Entry(task),
                JsonSerializer.Deserialize<TaskEntry>(step.BeforeJson, PlanningJson.Options)!
            );
            after = JsonNode
                .Parse(step.BeforeJson)!["items"]
                ?.Deserialize<List<TaskItemEntry>>(PlanningJson.Options)
                ?? [];
            foreach (var item in items.Where(item => after.All(other => other.Id != item.Id)))
            {
                db.TaskItems.Remove(item);
            }
            foreach (var item in after)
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
        tasks.Record(db, task, "undo", operation, before, TaskStore.Snapshot(task, after), now);
        return TaskStore.LogTarget(task);
    }

    private async Task<string> RestoreEvent(
        PlanningDbContext db,
        RecordVersionEntry step,
        DateTimeOffset now,
        Guid operation,
        CancellationToken ct
    )
    {
        var row = await db.Events.FirstAsync(item => item.UserId == UserId && item.Id == step.RecordId, ct);
        var before = EventStore.Snapshot(row);
        var version = row.Version + 1;
        if (step.BeforeJson != null)
        {
            PlanningHistory.Restore(
                db.Entry(row),
                JsonSerializer.Deserialize<EventEntry>(step.BeforeJson, PlanningJson.Options)!
            );
        }
        else if (await HeldSeries(db, row, ct) is { } series)
        {
            PlanningHistory.Restore(
                db.Entry(row),
                events.Occurrence(row.Id, series, row.OriginalStartUtc, row.OriginalStartDate, row.CreatedUtc)
            );
        }
        else
        {
            row.DeletedUtc = now;
        }
        row.Version = version;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
        events.Record(db, row, "undo", operation, before, now);
        return EventStore.LogTarget(row);
    }

    // The series of a date, when a provider has or had a copy of it.
    private async Task<EventEntry?> HeldSeries(PlanningDbContext db, EventEntry row, CancellationToken ct) =>
        row.SeriesId == null
            ? null
            : await db
                .Events.AsNoTracking()
                .FirstOrDefaultAsync(
                    item =>
                        item.UserId == UserId
                        && item.Id == row.SeriesId
                        && item.Provider != null
                        && item.LastSyncedUtc != null,
                    ct
                );
}
