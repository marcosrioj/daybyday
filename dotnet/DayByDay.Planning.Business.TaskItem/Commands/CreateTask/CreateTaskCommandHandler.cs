using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTask;

// One source makes one task. A request for a task that is already there answers that task and creates nothing.
internal sealed class CreateTaskCommandHandler(
    TaskStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null,
    UserLimits? limits = null
) : IRequestHandler<CreateTaskCommand, string>
{
    public async Task<string> Handle(CreateTaskCommand command, CancellationToken ct)
    {
        try
        {
            return await Create(command.Request, ct);
        }
        catch (DbUpdateException error) when (SourceRows.Refused(error))
        {
            // The same request arrived twice at once and the other one was saved first. Its task is there now.
            return await Create(command.Request, ct);
        }
    }

    private async Task<string> Create(TaskCreateRequestDto request, CancellationToken ct)
    {
        ops.Creating();
        var title = TaskRules.Title(request.Title);
        var description = TaskRules.Description(request.Description);
        var priority = TaskRules.Priority(request.Priority);
        var estimate = TaskRules.Estimate(request.EstimateMinutes);
        var reminders = TaskRules.Reminders(request.Reminders);
        var rule = TaskRules.Recurrence(request.Recurrence);
        var named = RecordSource.Named(request.Provider, request.ExternalId, TaskRules.Invalid);
        await using var db = await store.Open(ct);
        await using var guard = await PlanningQuota.Begin(db, store.UserId, limits is { Tasks: > 0 }, ct);
        var list = await store.FindList(db, request.ListId, false, ct)
            ?? (request.ListId == "@default" ? await FirstList(db, ct) : throw TaskStore.Missing());
        TaskEntry? parent = null;
        if (request.ParentId != null)
        {
            parent = await store.FindTask(db, request.ParentId, false, ct) ?? throw TaskStore.Missing();
            TaskRules.Parent(parent, list.Id, null);
        }
        TaskRules.Repeats(rule, request.DueDate, request.Deadline, parent != null);
        var (existing, id, source) = await Claim(db, request, named, title, list.Id, parent?.Id, ct);
        if (existing != null)
        {
            return ops.Found(existing.Value.ToString("D"));
        }
        await RequireRoom(db, ct);
        var now = clock.GetUtcNow();
        var row = new TaskEntry
        {
            Id = id,
            UserId = store.UserId,
            ListId = list.Id,
            ParentId = parent?.Id,
            Title = title,
            Description = description,
            DueDate = request.DueDate,
            Deadline = request.Deadline,
            Completed = request.Completed,
            CompletedUtc = request.Completed ? now : null,
            Position = await store.NextPosition(db, list.Id, ct),
            Priority = priority,
            EstimateMinutes = estimate,
            RemindersJson = PlanningJson.Write(reminders),
            RecurrenceRule = rule,
            LinksJson = "[]",
            Source = store.Source,
            Provider = source?.Provider,
            ExternalId = source?.ExternalId,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = list.ExternalId == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
        db.Tasks.Add(row);
        store.Record(db, row, "create", ops.Next(), null, TaskStore.Snapshot(row, []), now);
        await PlanningWrites.Save(db, ct);
        if (guard != null)
        {
            await guard.CommitAsync(ct);
        }
        if (log != null)
        {
            await log.Record(
                "task_create",
                TaskStore.LogTarget(row),
                [.. SourceRows.Log(named), .. ops.Activity]
            );
        }
        return row.Id.ToString("D");
    }

    // The task that a request already made, or the ID and source that a new one takes.
    private async Task<(Guid? Existing, Guid Id, RecordSource? Source)> Claim(
        PlanningDbContext db,
        TaskCreateRequestDto request,
        RecordSource? named,
        string title,
        Guid list,
        Guid? parent,
        CancellationToken ct
    )
    {
        var source = named ?? RecordSource.Typed(title, request.DueDate, request.Deadline, list, parent);
        var ids = named?.Ids(store.UserId, PlanningHistory.Task) ?? [];
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == store.UserId
                && (
                    (row.Provider == source.Provider && row.ExternalId == source.ExternalId)
                    || ids.Contains(row.Id)
                )
            )
            .ToArrayAsync(ct);
        var existing =
            named != null
                ? rows.FirstOrDefault(row => row.DeletedUtc == null)?.Id
                : await Same(db, request, title, list, parent, ct);
        if (existing != null)
        {
            return (existing, default, null);
        }
        // The task that held the source was deleted, completed or changed, so the new one takes the source over. Only a
        // deleted copy of the provider's own task keeps it.
        var holder = rows.FirstOrDefault(row =>
            row.Provider == source.Provider && row.ExternalId == source.ExternalId
        );
        if (holder is { ExternalEtag: null })
        {
            await db
                .Tasks.Where(row => row.Id == holder.Id)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.Provider, (string?)null)
                            .SetProperty(row => row.ExternalId, (string?)null),
                    ct
                );
        }
        return (
            null,
            ids.Except(rows.Select(row => row.Id)).FirstOrDefault(Guid.NewGuid()),
            holder?.ExternalEtag == null ? source : null
        );
    }

    // A typed request has no ID of its own. A task with its title and dates in the same place answers it, wherever that
    // task came from. Once the task is completed or changed, the same words ask for something new.
    private async Task<Guid?> Same(
        PlanningDbContext db,
        TaskCreateRequestDto request,
        string title,
        Guid list,
        Guid? parent,
        CancellationToken ct
    )
    {
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == store.UserId
                && row.DeletedUtc == null
                && row.Completed == request.Completed
                && row.ListId == list
                && row.ParentId == parent
                && row.DueDate == request.DueDate
                && row.Deadline == request.Deadline
            )
            .Select(row => new { row.Id, row.Title })
            .ToArrayAsync(ct);
        var name = RecordSource.Name(title);
        return rows.FirstOrDefault(row => RecordSource.Name(row.Title) == name)?.Id;
    }

    // A user keeps a bounded number of tasks. The count runs under the user's quota lock (see PlanningQuota), so it
    // cannot be raced. Completing a repeating task never counts as creating one.
    private async Task RequireRoom(PlanningDbContext db, CancellationToken ct)
    {
        if (
            limits is { Tasks: > 0 }
            && await db.Tasks.CountAsync(row => row.UserId == store.UserId && row.DeletedUtc == null, ct)
                >= limits.Tasks
        )
        {
            throw new ApiErrorException("task_limit", 409);
        }
    }

    // The first task of a new user lands in a list that user never had to create.
    private async Task<TaskListEntry> FirstList(PlanningDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var list = new TaskListEntry
        {
            Id = Guid.NewGuid(),
            UserId = store.UserId,
            Title = "My Tasks",
            Position = 0,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = SyncStates.LocalOnly,
        };
        db.TaskLists.Add(list);
        await PlanningWrites.Save(db, ct);
        return list;
    }
}
