using System.Globalization;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

internal sealed partial class TaskStore
{
    private const long PositionStep = 1024;

    private static async Task Save(PlanningDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ApiErrorException.Conflict;
        }
    }

    // A member keeps a bounded number of tasks. The count runs under the member's quota lock (see PlanningQuota), so it
    // cannot be raced. Completing a repeating task never counts as creating one.
    private async Task CheckQuota(PlanningDbContext db, CancellationToken ct)
    {
        if (
            limits is { Tasks: > 0 }
            && !UserRoles.IsOwner(UserId)
            && await db.Tasks.CountAsync(row => row.UserId == UserId && row.DeletedUtc == null, ct)
                >= limits.Tasks
        )
        {
            throw new ApiErrorException("task_limit", 409);
        }
    }

    private async Task<long> NextPosition(PlanningDbContext db, Guid listId, CancellationToken ct) =>
        (
            await db
                .Tasks.Where(row => row.UserId == UserId && row.ListId == listId)
                .MaxAsync(row => (long?)row.Position, ct)
            ?? 0
        ) + PositionStep;

    private Task<TaskItemEntry[]> ItemsOf(PlanningDbContext db, Guid taskId, CancellationToken ct) =>
        db
            .TaskItems.AsNoTracking()
            .Where(item => item.UserId == UserId && item.TaskId == taskId)
            .OrderBy(item => item.Position)
            .ThenBy(item => item.Id)
            .ToArrayAsync(ct);

    private void Record(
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
            WriteSource.Of(http),
            before,
            after,
            now
        );

    // ---- create ----

    public async Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct)
    {
        var title = TaskRules.Title(request.Title);
        var description = TaskRules.Description(request.Description);
        var priority = TaskRules.Priority(request.Priority);
        var estimate = TaskRules.Estimate(request.EstimateMinutes);
        var reminders = TaskRules.Reminders(request.Reminders);
        var rule = TaskRules.Recurrence(request.Recurrence);
        await using var db = await Open(ct);
        await using var guard = await PlanningQuota.Begin(db, UserId, limits is { Tasks: > 0 }, ct);
        await CheckQuota(db, ct);
        var list = await FindList(db, request.ListId, false, ct)
            ?? (request.ListId == "@default" ? await EnsureDefaultList(db, ct) : throw Missing());
        TaskEntry? parent = null;
        if (request.ParentId != null)
        {
            parent = await FindTask(db, request.ParentId, false, ct) ?? throw Missing();
            RequireParent(parent, list.Id, null);
        }
        RequireRule(rule, request.DueDate, request.Deadline, parent != null);
        var now = clock.GetUtcNow();
        var row = new TaskEntry
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            ListId = list.Id,
            ParentId = parent?.Id,
            Title = title,
            Description = description,
            DueDate = request.DueDate,
            Deadline = request.Deadline,
            Completed = request.Completed,
            CompletedUtc = request.Completed ? now : null,
            Position = await NextPosition(db, list.Id, ct),
            Priority = priority,
            EstimateMinutes = estimate,
            RemindersJson = PlanningJson.Write(reminders),
            RecurrenceRule = rule,
            LinksJson = "[]",
            Source = WriteSource.Of(http),
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = list.GoogleId == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
        db.Tasks.Add(row);
        Record(db, row, "create", ops.Next(), null, Snapshot(row, []), now);
        await Save(db, ct);
        if (guard != null)
        {
            await guard.CommitAsync(ct);
        }
        if (log != null)
        {
            await log.Record("task_create", $"list={list.Id:D} task={row.Id:D}");
        }
        return row.Id.ToString("D");
    }

    // The first task of a new installation lands in a list the owner never had to create.
    private async Task<TaskListEntry> EnsureDefaultList(PlanningDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var list = new TaskListEntry
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            Title = "My Tasks",
            Position = 0,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = SyncStates.LocalOnly,
        };
        db.TaskLists.Add(list);
        await Save(db, ct);
        return list;
    }

    private static void RequireParent(TaskEntry parent, Guid listId, Guid? self)
    {
        if (parent.ListId != listId || parent.ParentId != null || parent.ReadOnly || parent.Id == self)
        {
            throw TaskRules.Invalid(
                "parentId",
                "A subtask needs an editable top-level task in the same list."
            );
        }
    }

    private static void RequireRule(string? rule, DateOnly? due, DateOnly? deadline, bool subtask)
    {
        if (rule == null)
        {
            return;
        }
        if (subtask || due == null || deadline != null)
        {
            throw TaskRules.Invalid(
                "recurrence",
                "A repeating task needs a scheduled date, no deadline and no parent."
            );
        }
    }

    // ---- edit ----

    public async Task<(string Id, string Etag)> Edit(
        string id,
        string? etag,
        TaskEdit edit,
        string action,
        string operation,
        Func<TaskEntry, DateOnly?>? expectNext,
        CancellationToken ct
    )
    {
        await using var db = await Open(ct);
        var row = await FindTask(db, id, true, ct) ?? throw Missing();
        if (row.ReadOnly)
        {
            throw new ApiErrorException("google_task_read_only");
        }
        if (!Etags.Matches(etag, row.Version))
        {
            throw ApiErrorException.Conflict;
        }
        var items = await ItemsOf(db, row.Id, ct);
        var before = Snapshot(row, items);
        var fields = Fields.Of(row);
        var operationId = ops.Next();
        var now = clock.GetUtcNow();
        var wasCompleted = row.Completed;
        var list = await Apply(db, row, edit, now, operationId, ct);
        TaskEntry? next = null;
        if (!wasCompleted && row.Completed && row.RecurrenceRule != null)
        {
            if (expectNext != null && expectNext(row) is { } expected)
            {
                if (SpawnDate(row) != expected)
                {
                    throw ApiErrorException.Conflict;
                }
            }
            next = await Spawn(db, row, items, now, operationId, ct);
        }
        row.Version++;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.GoogleId, row.SyncState);
        Record(db, row, operation, operationId, before, Snapshot(row, items), now);
        await Save(db, ct);
        if (log != null)
        {
            await log.Record(action, $"list={list.Id:D} task={row.Id:D}", fields.Changes(Fields.Of(row)));
        }
        _ = next;
        return (row.Id.ToString("D"), Etags.Of(row.Version));
    }

    private async Task<TaskListEntry> Apply(
        PlanningDbContext db,
        TaskEntry row,
        TaskEdit edit,
        DateTimeOffset now,
        Guid operationId,
        CancellationToken ct
    )
    {
        var list = await db.TaskLists.FirstOrDefaultAsync(
            item => item.Id == row.ListId && item.UserId == UserId,
            ct
        ) ?? throw Missing();
        if (edit.ListId.Set)
        {
            var target = await FindList(db, edit.ListId.Value, false, ct) ?? throw Missing();
            if (target.Id != row.ListId)
            {
                if (row.ParentId != null)
                {
                    throw TaskRules.Invalid("listId", "Move the parent task to move its subtasks.");
                }
                row.ListId = target.Id;
                row.Position = await NextPosition(db, target.Id, ct);
                await MoveChildren(db, row, target.Id, now, operationId, ct);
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
                var parent = await FindTask(db, edit.ParentId.Value, false, ct) ?? throw Missing();
                RequireParent(parent, row.ListId, row.Id);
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
        RequireRule(row.RecurrenceRule, row.DueDate, row.Deadline, row.ParentId != null);
        if (edit.Completed.Set && edit.Completed.Value != row.Completed)
        {
            row.Completed = edit.Completed.Value;
            row.CompletedUtc = row.Completed ? now : null;
        }
        return list;
    }

    private async Task MoveChildren(
        PlanningDbContext db,
        TaskEntry parent,
        Guid listId,
        DateTimeOffset now,
        Guid operationId,
        CancellationToken ct
    )
    {
        var children = await db
            .Tasks.Where(child =>
                child.UserId == UserId && child.ParentId == parent.Id && child.DeletedUtc == null
            )
            .ToArrayAsync(ct);
        foreach (var child in children)
        {
            var items = await ItemsOf(db, child.Id, ct);
            var before = Snapshot(child, items);
            child.ListId = listId;
            child.Version++;
            child.UpdatedUtc = now;
            child.SyncState = SyncStates.AfterLocalEdit(child.GoogleId, child.SyncState);
            Record(db, child, "update", operationId, before, Snapshot(child, items), now);
        }
    }

    // The date the next copy of a repeating task takes. COUNT bounds the series.
    private static DateOnly? SpawnDate(TaskEntry done)
    {
        if (done.DueDate is not { } due || RecurrenceRule.TryParse(done.RecurrenceRule) is not { } rule)
        {
            return null;
        }
        return rule.Count is <= 1 ? null : rule.Next(due, due);
    }

    private async Task<TaskEntry?> Spawn(
        PlanningDbContext db,
        TaskEntry done,
        TaskItemEntry[] items,
        DateTimeOffset now,
        Guid operationId,
        CancellationToken ct
    )
    {
        if (SpawnDate(done) is not { } date || RecurrenceRule.TryParse(done.RecurrenceRule) is not { } rule)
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
            UserId = UserId,
            ListId = done.ListId,
            Title = done.Title,
            Description = done.Description,
            DueDate = date,
            Position = await NextPosition(db, done.ListId, ct),
            Priority = done.Priority,
            EstimateMinutes = done.EstimateMinutes,
            RemindersJson = "[]",
            RecurrenceRule = text,
            LinksJson = "[]",
            Source = WriteSource.Of(http),
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = done.GoogleId == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
        };
        db.Tasks.Add(copy);
        var fresh = items
            .Select(item => new TaskItemEntry
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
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
        Record(db, copy, "create", operationId, null, Snapshot(copy, fresh), now);
        return copy;
    }

    public Task<(string Id, string Etag)> Update(
        string id,
        GoogleTaskUpdateRequestDto request,
        CancellationToken ct
    ) => Edit(id, request.Etag, TaskEdit.From(request), "task_update", "update", null, ct);

    public Task<(string Id, string Etag)> Patch(
        string id,
        Models.Planning.Dtos.Planner.TaskPatchDto patch,
        CancellationToken ct
    ) => Edit(id, patch.Etag, TaskEdit.From(patch), "task_update", "update", null, ct);

    public async Task<string> UpdateId(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct) =>
        (await Update(id, request, ct)).Id;

    public async Task<string> UpdateEtag(
        string id,
        GoogleTaskUpdateRequestDto request,
        CancellationToken ct
    ) => (await Update(id, request, ct)).Etag;

    public async Task<string> PatchEtag(
        string id,
        Models.Planning.Dtos.Planner.TaskPatchDto patch,
        CancellationToken ct
    ) => (await Patch(id, patch, ct)).Etag;

    public Task<string> CompleteDay(string id, GoogleTaskDayRequestDto request, CancellationToken ct) =>
        SetCompletion(
            id,
            new(request.Etag, request.ListId, request.DueDate, true),
            true,
            request.NextDate,
            ct
        );

    public async Task<string> SetCompletion(
        string id,
        GoogleTaskCompletionRequestDto request,
        bool day,
        DateOnly? nextDate,
        CancellationToken ct
    )
    {
        await using (var db = await Open(ct))
        {
            var row = await FindTask(db, id, false, ct) ?? throw Missing();
            var list = await FindList(db, request.ListId, false, ct);
            if (list == null || list.Id != row.ListId)
            {
                throw Missing();
            }
            if (!Etags.Matches(request.Etag, row.Version) || row.DueDate != request.DueDate)
            {
                throw ApiErrorException.Conflict;
            }
            if (day)
            {
                if (
                    !request.Completed
                    || row.Completed
                    || row.ParentId != null
                    || row.Deadline != null
                    || row.RecurrenceRule == null
                )
                {
                    throw ApiErrorException.Conflict;
                }
            }
        }
        var edit = new TaskEdit(
            Opt<string>.None,
            Opt<string>.None,
            Opt<string>.None,
            Opt<string>.None,
            Opt<DateOnly?>.None,
            Opt<DateOnly?>.None,
            Opt<bool>.Of(request.Completed),
            Opt<int?>.None,
            Opt<int?>.None,
            Opt<Models.Planning.Dtos.Planner.TaskReminderDto[]?>.None,
            Opt<string?>.None,
            Opt<string?>.None
        );
        var result = await Edit(
            id,
            request.Etag,
            edit,
            day ? "task_complete_day" : "task_completion",
            request.Completed ? "complete" : "reopen",
            day ? _ => nextDate : null,
            ct
        );
        return result.Id;
    }

    // ---- delete ----

    public async Task<bool> Delete(string id, string? listId, string etag, CancellationToken ct)
    {
        await using var db = await Open(ct);
        var row = await FindTask(db, id, true, ct) ?? throw Missing();
        if (!string.IsNullOrEmpty(listId))
        {
            var list = await FindList(db, listId, false, ct);
            if (list == null || list.Id != row.ListId)
            {
                throw Missing();
            }
        }
        if (row.ReadOnly)
        {
            throw new ApiErrorException("google_task_read_only");
        }
        if (!Etags.Matches(etag, row.Version))
        {
            throw ApiErrorException.Conflict;
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        var children = await db
            .Tasks.Where(child =>
                child.UserId == UserId && child.ParentId == row.Id && child.DeletedUtc == null
            )
            .ToArrayAsync(ct);
        var fields = Fields.Of(row);
        foreach (var task in children.Append(row))
        {
            var items = await ItemsOf(db, task.Id, ct);
            var before = Snapshot(task, items);
            task.DeletedUtc = now;
            task.Version++;
            task.UpdatedUtc = now;
            task.SyncState = SyncStates.AfterLocalEdit(task.GoogleId, task.SyncState);
            Record(db, task, "delete", operationId, before, Snapshot(task, items), now);
        }
        await Save(db, ct);
        if (log != null)
        {
            await log.Record("task_delete", $"list={row.ListId:D} task={row.Id:D}", fields.Changes(null));
        }
        return true;
    }

    // ---- change log fields ----

    internal sealed record Fields(
        string Title,
        string Description,
        DateOnly? Due,
        DateOnly? Deadline,
        string? Parent,
        bool Completed,
        short Priority,
        int? Estimate,
        string? Recurrence
    )
    {
        public static Fields Of(TaskEntry row) =>
            new(
                row.Title,
                row.Description,
                row.DueDate,
                row.Deadline,
                row.ParentId?.ToString("D"),
                row.Completed,
                row.Priority,
                row.EstimateMinutes,
                row.RecurrenceRule
            );

        private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;

        private static string? Date(DateOnly? value) =>
            value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public FieldChange[] Changes(Fields? after) =>
            [
                new("Title", Text(Title), Text(after?.Title)),
                new("Description", Text(Description), Text(after?.Description)),
                new("Scheduled date", Date(Due), Date(after?.Due)),
                new("Deadline", Date(Deadline), Date(after?.Deadline)),
                new("Parent task", Parent, after == null ? null : after.Parent),
                new(
                    "Status",
                    Completed ? "Completed" : "Open",
                    after == null ? null
                        : after.Completed ? "Completed"
                        : "Open"
                ),
                new(
                    "Priority",
                    Priority == 0 ? null : Priority.ToString(CultureInfo.InvariantCulture),
                    after == null || after.Priority == 0
                        ? null
                        : after.Priority.ToString(CultureInfo.InvariantCulture)
                ),
                new(
                    "Estimate (minutes)",
                    Estimate?.ToString(CultureInfo.InvariantCulture),
                    after?.Estimate?.ToString(CultureInfo.InvariantCulture)
                ),
                new("Repeat rule", Recurrence, after?.Recurrence),
            ];
    }
}
