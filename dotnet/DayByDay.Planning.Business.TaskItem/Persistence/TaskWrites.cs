using System.Globalization;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

internal sealed partial class TaskStore
{
    private const long PositionStep = 1024;

    // The name of a task in the activity log.
    internal static string LogTarget(TaskEntry row) => $"list={row.ListId:D} task={row.Id:D}";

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

    // A user keeps a bounded number of tasks. The count runs under the user's quota lock (see PlanningQuota), so it
    // cannot be raced. Completing a repeating task never counts as creating one.
    private async Task CheckQuota(PlanningDbContext db, CancellationToken ct)
    {
        if (
            limits is { Tasks: > 0 }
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
            now,
            user.Agent
        );

    // ---- create ----

    public async Task<string> Create(TaskCreateRequestDto request, CancellationToken ct)
    {
        try
        {
            return await Insert(request, ct);
        }
        catch (DbUpdateException error) when (SourceRows.Refused(error))
        {
            // The same request arrived twice at once and the other one was saved first. Its task is there now.
            return await Insert(request, ct);
        }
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
        var ids = named?.Ids(UserId, PlanningHistory.Task) ?? [];
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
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
                row.UserId == UserId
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

    private async Task<string> Insert(TaskCreateRequestDto request, CancellationToken ct)
    {
        ops.Creating();
        var title = TaskRules.Title(request.Title);
        var description = TaskRules.Description(request.Description);
        var priority = TaskRules.Priority(request.Priority);
        var estimate = TaskRules.Estimate(request.EstimateMinutes);
        var reminders = TaskRules.Reminders(request.Reminders);
        var rule = TaskRules.Recurrence(request.Recurrence);
        var named = RecordSource.Named(request.Provider, request.ExternalId, TaskRules.Invalid);
        await using var db = await Open(ct);
        await using var guard = await PlanningQuota.Begin(db, UserId, limits is { Tasks: > 0 }, ct);
        var list = await FindList(db, request.ListId, false, ct)
            ?? (request.ListId == "@default" ? await EnsureDefaultList(db, ct) : throw Missing());
        TaskEntry? parent = null;
        if (request.ParentId != null)
        {
            parent = await FindTask(db, request.ParentId, false, ct) ?? throw Missing();
            RequireParent(parent, list.Id, null);
        }
        RequireRule(rule, request.DueDate, request.Deadline, parent != null);
        var (existing, id, source) = await Claim(db, request, named, title, list.Id, parent?.Id, ct);
        if (existing != null)
        {
            return ops.Found(existing.Value.ToString("D"));
        }
        await CheckQuota(db, ct);
        var now = clock.GetUtcNow();
        var row = new TaskEntry
        {
            Id = id,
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
            Provider = source?.Provider,
            ExternalId = source?.ExternalId,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = list.ExternalId == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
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
            await log.Record("task_create", LogTarget(row), SourceRows.Log(named));
        }
        return row.Id.ToString("D");
    }

    // The first task of a new user lands in a list that user never had to create.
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
        CancellationToken ct
    )
    {
        await using var db = await Open(ct);
        var row = await FindTask(db, id, true, ct) ?? throw Missing();
        if (row.ReadOnly)
        {
            throw new ApiErrorException("task_read_only");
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
        var (from, to, moved) = await Apply(db, row, edit, now, operationId, ct);
        var next =
            !wasCompleted && row.Completed && row.RecurrenceRule != null
                ? await Spawn(db, row, items, now, operationId, ct)
                : null;
        row.Version++;
        row.UpdatedUtc = now;
        row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
        Record(db, row, operation, operationId, before, Snapshot(row, items), now);
        await Save(db, ct);
        if (log != null)
        {
            // The task itself comes first, because it is the one the caller named.
            var list = new FieldChange("List", from.Title, to.Title);
            await log.Record(action, LogTarget(row), [.. fields.Changes(Fields.Of(row)), list]);
            await log.RecordMany("task_update", moved.Select(LogTarget), list);
            if (next != null)
            {
                await log.Record(
                    "task_repeat",
                    LogTarget(next),
                    new FieldChange("Scheduled date", Fields.Date(row.DueDate), Fields.Date(next.DueDate))
                );
            }
        }
        return (row.Id.ToString("D"), Etags.Of(row.Version));
    }

    // Answers the list the task was in, the one it is in now and the subtasks that moved with it.
    private async Task<(TaskListEntry From, TaskListEntry To, TaskEntry[] Moved)> Apply(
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
        var from = list;
        TaskEntry[] moved = [];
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
                moved = await MoveChildren(db, row, target.Id, now, operationId, ct);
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
        return (from, list, moved);
    }

    private async Task<TaskEntry[]> MoveChildren(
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
            child.SyncState = SyncStates.AfterLocalEdit(child.ExternalEtag, child.SyncState);
            Record(db, child, "update", operationId, before, Snapshot(child, items), now);
        }
        return children;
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
            SyncState = done.ExternalEtag == null ? SyncStates.LocalOnly : SyncStates.PendingPush,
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
        TaskUpdateRequestDto request,
        CancellationToken ct
    ) => Edit(id, request.Etag, TaskEdit.From(request), "task_update", "update", ct);

    public Task<(string Id, string Etag)> Patch(
        string id,
        Models.Planning.Dtos.Planner.TaskPatchDto patch,
        CancellationToken ct
    ) =>
        Edit(
            id,
            patch.Etag ?? throw TaskRules.Invalid("etag", "Send the etag of the task you read."),
            TaskEdit.From(patch),
            "task_update",
            "update",
            ct
        );

    public async Task<string> UpdateId(string id, TaskUpdateRequestDto request, CancellationToken ct) =>
        (await Update(id, request, ct)).Id;

    public async Task<string> UpdateEtag(string id, TaskUpdateRequestDto request, CancellationToken ct) =>
        (await Update(id, request, ct)).Etag;

    public async Task<string> PatchEtag(
        string id,
        Models.Planning.Dtos.Planner.TaskPatchDto patch,
        CancellationToken ct
    ) => (await Patch(id, patch, ct)).Etag;

    public async Task<string> SetCompletion(string id, TaskCompletionRequestDto request, CancellationToken ct)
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
            "task_completion",
            request.Completed ? "complete" : "reopen",
            ct
        );
        return result.Id;
    }

    // ---- delete ----

    public async Task<bool> Delete(string id, string? listId, string etag, CancellationToken ct)
    {
        await using var db = await Open(ct);
        if (
            ops.Current is { } batch
            && Guid.TryParse(id, out var key)
            && await db.RecordVersions.AnyAsync(
                step =>
                    step.UserId == UserId
                    && step.OperationId == batch
                    && step.RecordId == key
                    && step.Operation == "delete",
                ct
            )
        )
        {
            // An earlier item of this batch deleted the task, as a subtask goes with its parent.
            return true;
        }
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
            throw new ApiErrorException("task_read_only");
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
        TaskEntry[] gone = [row, .. children];
        var fields = gone.Select(Fields.Of).ToArray();
        foreach (var task in gone)
        {
            var items = await ItemsOf(db, task.Id, ct);
            var before = Snapshot(task, items);
            task.DeletedUtc = now;
            task.Version++;
            task.UpdatedUtc = now;
            task.SyncState = SyncStates.AfterLocalEdit(task.ExternalEtag, task.SyncState);
            Record(db, task, "delete", operationId, before, Snapshot(task, items), now);
        }
        await Save(db, ct);
        if (log != null)
        {
            foreach (var (task, before) in gone.Zip(fields))
            {
                await log.Record("task_delete", LogTarget(task), before.Changes(null));
            }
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
        string? Reminders,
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
                Text(
                    string.Join(
                        ", ",
                        PlanningJson
                            .TaskReminders(row.RemindersJson)
                            .Select(item =>
                                item.AtUtc.UtcDateTime.ToString(
                                    "yyyy-MM-dd HH:mm:ss' UTC'",
                                    CultureInfo.InvariantCulture
                                )
                            )
                    )
                ),
                row.RecurrenceRule
            );

        private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;

        internal static string? Date(DateOnly? value) =>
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
                new("Reminders", Reminders, after?.Reminders),
                new("Repeat rule", Recurrence, after?.Recurrence),
            ];
    }
}
