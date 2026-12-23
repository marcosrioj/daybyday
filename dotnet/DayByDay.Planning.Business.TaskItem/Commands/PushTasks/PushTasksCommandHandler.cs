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

// Sends the edits, moves and deletions of the tasks a provider holds and then creates the new ones there. A subtask is in
// the list of its task at the provider too, also while the task waits for its own move.
internal sealed class PushTasksCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    SyncOptions options
) : IRequestHandler<PushTasksCommand, SyncStepResult>
{
    private Guid UserId => user.UserId;

    public Task<SyncStepResult> Handle(PushTasksCommand command, CancellationToken ct)
    {
        var provider = command.Provider;
        var push = new ProviderPush(factory, UserId, provider, clock.GetUtcNow());
        var places = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var task in command.Held.Tasks)
        {
            places[task.Id] = task.ListId;
        }
        return push.Run(
            () => Update(provider, push, places, ct),
            () => command.New ? Create(provider, push, places, ct) : Task.CompletedTask
        );
    }

    private async Task Create(
        IPlanningProvider provider,
        ProviderPush push,
        Dictionary<string, string> places,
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
            // A task waits for its list, and a subtask for its parent, to exist at the provider.
            var parentExternal = await ParentAt(db, provider, row, ct);
            var listExternal = await ListAt(db, provider, row, parentExternal, places, ct);
            if (listExternal == null || (row.ParentId != null && parentExternal == null))
            {
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            Created created;
            try
            {
                created = await provider.CreateTask(
                    new(
                        listExternal,
                        parentExternal,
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

    // Places holds the list that each task is in at the provider.
    private async Task Update(
        IPlanningProvider provider,
        ProviderPush push,
        Dictionary<string, string> places,
        CancellationToken ct
    )
    {
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.Provider == provider.Id
                && row.SyncState == SyncStates.PendingPush
                && row.ExternalEtag != null
                && !row.ReadOnly
            )
            .OrderBy(row => row.ParentId != null)
            .ThenBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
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
            var parent = await ParentAt(db, provider, row, ct);
            var target = await ListAt(db, provider, row, parent, places, ct);
            var place = places.GetValueOrDefault(row.ExternalId!) ?? target;
            if (place == null || (target == null && row.DeletedUtc == null))
            {
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            var held = new Created(row.ExternalId!, row.ExternalEtag ?? "");
            string? etag = null;
            try
            {
                if (row.DeletedUtc != null)
                {
                    await provider.DeleteTask(held.ExternalId, place, held.Etag, ct);
                }
                else
                {
                    if (place != target)
                    {
                        var move = new TaskMove(held.ExternalId, held.Etag, place, target!, parent);
                        held = await Move(db, provider, push, row, move, places, ct);
                        place = move.ToListId;
                    }
                    etag = await provider.PushTask(
                        new(
                            held.ExternalId,
                            place,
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
                        await provider.ReadTask(held.ExternalId, place, ct) is { } remote
                            ? PlanningJson.Write(remote)
                            : null,
                    ct,
                    row.DeletedUtc != null ? row.Version : null
                );
                continue;
            }
            await push.Settle(SyncQueues.Task, id, row.Version, etag, truncated, ct);
        }
    }

    // Moves a task and looks for its subtasks in the new list. Those that went with it have a new etag there, which is not a
    // change of somebody else. The others wait to be moved themselves.
    private async Task<Created> Move(
        PlanningDbContext db,
        IPlanningProvider provider,
        ProviderPush push,
        TaskEntry row,
        TaskMove move,
        Dictionary<string, string> places,
        CancellationToken ct
    )
    {
        var moved = await provider.MoveTask(move, ct);
        await push.Moved(row.Id, moved, ct);
        places[moved.ExternalId] = move.ToListId;
        var subtasks = await db
            .Tasks.AsNoTracking()
            .Where(item =>
                item.UserId == UserId
                && item.ParentId == row.Id
                && item.Provider == provider.Id
                && item.ExternalEtag != null
            )
            .Select(item => new { item.Id, item.ExternalId })
            .ToArrayAsync(ct);
        foreach (var subtask in subtasks)
        {
            if (await provider.ReadTask(subtask.ExternalId!, move.ToListId, ct) is { } there)
            {
                await push.Moved(subtask.Id, new(there.Id, there.Etag), ct);
                places[there.Id] = move.ToListId;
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

    private static Task<string?> ParentAt(
        PlanningDbContext db,
        IPlanningProvider provider,
        TaskEntry row,
        CancellationToken ct
    ) =>
        db
            .Tasks.Where(item =>
                item.Id == row.ParentId && item.Provider == provider.Id && item.ExternalEtag != null
            )
            .Select(item => item.ExternalId)
            .FirstOrDefaultAsync(ct);

    // The list that a task belongs in at the provider. A subtask belongs where the provider has its task.
    private static async Task<string?> ListAt(
        PlanningDbContext db,
        IPlanningProvider provider,
        TaskEntry row,
        string? parent,
        Dictionary<string, string> places,
        CancellationToken ct
    ) =>
        parent != null && places.TryGetValue(parent, out var list)
            ? list
            : await db
                .TaskLists.Where(item => item.Id == row.ListId && item.Provider == provider.Id)
                .Select(item => item.ExternalId)
                .FirstOrDefaultAsync(ct);
}
