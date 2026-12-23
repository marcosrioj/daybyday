using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushTasks;

// Sends the edits, moves and deletions of the tasks a provider holds, and creates the new ones there. A task is under the
// same task at the provider as it is here, and in the list of that task, also while that one waits for its own move.
internal sealed class PushTasksCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    SyncOptions options
) : IRequestHandler<PushTasksCommand, SyncStepResult>
{
    private Guid UserId => user.UserId;

    // Where the provider has a task: in a list, and under another task when it is a subtask.
    private sealed record Place(string ListId, string? ParentId);

    public Task<SyncStepResult> Handle(PushTasksCommand command, CancellationToken ct)
    {
        var provider = command.Provider;
        var push = new ProviderPush(factory, UserId, provider, clock.GetUtcNow());
        var places = new Dictionary<string, Place>(StringComparer.Ordinal);
        foreach (var task in command.Held.Tasks)
        {
            places[task.Id] = new(task.ListId, task.ParentId);
        }
        Guid[] waiting = [];
        // The provider deletes the subtasks of a task with it, so the deletions come last. Those that left the task are out by
        // then, also when they went to a new one.
        return push.Run(
            async () =>
                waiting = await Update(await Pending(provider, false, ct), provider, push, places, ct),
            () => command.New ? Create(provider, push, places, ct) : Task.CompletedTask,
            () => Update(waiting, provider, push, places, ct),
            async () => await Update(await Pending(provider, true, ct), provider, push, places, ct)
        );
    }

    // The tasks with an edit or a deletion that was not sent, each before its subtasks.
    private async Task<Guid[]> Pending(IPlanningProvider provider, bool deleted, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.Provider == provider.Id
                && row.SyncState == SyncStates.PendingPush
                && row.ExternalEtag != null
                && row.DeletedUtc != null == deleted
                && !row.ReadOnly
            )
            .OrderBy(row => row.ParentId != null)
            .ThenBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
    }

    private async Task Create(
        IPlanningProvider provider,
        ProviderPush push,
        Dictionary<string, Place> places,
        CancellationToken ct
    )
    {
        await using var list = await factory.CreateDbContextAsync(ct);
        // A task before its subtasks, so a subtask finds the external ID of its parent.
        var ids = await list
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.ParentId != null)
            .ThenBy(row => row.CreatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .Tasks.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { ExternalEtag: null, DeletedUtc: null } || !SyncRules.Creatable(row.SyncState))
            {
                continue;
            }
            if (!(await push.Gate(db, SyncQueues.Task, id, ct)).Due)
            {
                continue;
            }
            if (await Target(db, provider, row, places, ct) is not { } target)
            {
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            Created created;
            try
            {
                created = await provider.CreateTask(
                    new(
                        target.ListId,
                        target.ParentId,
                        row.Title,
                        text,
                        row.DueDate,
                        row.Deadline,
                        row.Completed
                    ),
                    ct
                );
            }
            catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
            {
                await push.Refused(SyncQueues.Task, id, error, ct);
                continue;
            }
            await push.Link(
                SyncQueues.Task,
                id,
                row.Version,
                created.ExternalId,
                created.Etag,
                truncated,
                ct
            );
        }
    }

    // Answers the tasks that wait because the provider does not hold their list or the task they are under yet.
    private async Task<Guid[]> Update(
        Guid[] ids,
        IPlanningProvider provider,
        ProviderPush push,
        Dictionary<string, Place> places,
        CancellationToken ct
    )
    {
        var waiting = new List<Guid>();
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .Tasks.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { SyncState: SyncStates.PendingPush })
            {
                continue;
            }
            if (!(await push.Gate(db, SyncQueues.Task, id, ct)).Due)
            {
                continue;
            }
            var target = await Target(db, provider, row, places, ct);
            var place = places.GetValueOrDefault(row.ExternalId!) ?? target;
            if (place == null || (target == null && row.DeletedUtc == null))
            {
                waiting.Add(id);
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            var held = new Created(row.ExternalId!, row.ExternalEtag ?? "");
            string? etag = null;
            try
            {
                if (row.DeletedUtc != null)
                {
                    await provider.DeleteTask(held.ExternalId, place.ListId, held.Etag, ct);
                }
                else
                {
                    if (place != target)
                    {
                        var move = new TaskMove(
                            held.ExternalId,
                            held.Etag,
                            place.ListId,
                            target!.ListId,
                            target.ParentId
                        );
                        held = await Move(db, provider, push, row, move, places, ct);
                        place = target;
                    }
                    etag = await provider.PushTask(
                        new(
                            held.ExternalId,
                            place.ListId,
                            held.Etag,
                            row.Title,
                            text,
                            row.DueDate,
                            row.Deadline,
                            row.Completed
                        ),
                        ct
                    );
                }
            }
            catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
            {
                await push.Failed(
                    SyncQueues.Task,
                    id,
                    error,
                    async () =>
                        await provider.ReadTask(held.ExternalId, place.ListId, ct) is { } remote
                            ? PlanningJson.Write(remote)
                            : null,
                    ct,
                    row.DeletedUtc != null ? row.Version : null
                );
                continue;
            }
            await push.Settle(SyncQueues.Task, id, row.Version, etag, truncated, ct);
        }
        return waiting.ToArray();
    }

    // Moves a task. When it goes to another list, the subtasks that the provider has under it are looked for there. Those that
    // went with it have a new etag, which is not a change of somebody else. The others wait to be moved themselves.
    private async Task<Created> Move(
        PlanningDbContext db,
        IPlanningProvider provider,
        ProviderPush push,
        TaskEntry row,
        TaskMove move,
        Dictionary<string, Place> places,
        CancellationToken ct
    )
    {
        var moved = await provider.MoveTask(move, ct);
        await push.Moved(row.Id, moved, ct);
        places[moved.ExternalId] = new(move.ToListId, move.ExternalParentId);
        if (move.FromListId == move.ToListId)
        {
            return moved;
        }
        var under = places
            .Where(item => item.Value.ParentId == move.ExternalId)
            .Select(item => item.Key)
            .ToArray();
        var subtasks = await db
            .Tasks.AsNoTracking()
            .Where(item =>
                item.UserId == UserId
                && item.Provider == provider.Id
                && item.ExternalEtag != null
                && under.Contains(item.ExternalId!)
            )
            .Select(item => new { item.Id, item.ExternalId })
            .ToArrayAsync(ct);
        foreach (var subtask in subtasks)
        {
            if (await provider.ReadTask(subtask.ExternalId!, move.ToListId, ct) is { } there)
            {
                await push.Moved(subtask.Id, new(there.Id, there.Etag), ct);
                places[there.Id] = new(move.ToListId, there.ParentId);
                continue;
            }
            await db
                .Tasks.Where(item => item.Id == subtask.Id && item.SyncState == SyncStates.Synced)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(item => item.SyncState, SyncStates.PendingPush),
                    ct
                );
        }
        return moved;
    }

    // Where a task belongs at the provider, or null while its list or the task it is under does not exist there. A subtask
    // belongs in the list that its task has there. A deleted task holds no subtasks, and a deletion waits for no task.
    private static async Task<Place?> Target(
        PlanningDbContext db,
        IPlanningProvider provider,
        TaskEntry row,
        Dictionary<string, Place> places,
        CancellationToken ct
    )
    {
        var above =
            row.DeletedUtc != null
                ? null
                : await db
                    .Tasks.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == row.ParentId && item.DeletedUtc == null, ct);
        if (above != null && (above.Provider != provider.Id || above.ExternalEtag == null))
        {
            return null;
        }
        if (above != null && places.TryGetValue(above.ExternalId!, out var there))
        {
            return new(there.ListId, above.ExternalId);
        }
        var list = await db
            .TaskLists.Where(item => item.Id == row.ListId && item.Provider == provider.Id)
            .Select(item => item.ExternalId)
            .FirstOrDefaultAsync(ct);
        if (list == null)
        {
            return null;
        }
        // The provider can have the task under one that is not here. Nobody changed that here, so it stays there.
        if (
            above == null
            && places.GetValueOrDefault(row.ExternalId ?? "") is { ParentId: { } other } held
            && held.ListId == list
            && !await db.Tasks.AnyAsync(
                item => item.UserId == row.UserId && item.Provider == provider.Id && item.ExternalId == other,
                ct
            )
        )
        {
            return held;
        }
        return new(list, above?.ExternalId);
    }
}
