using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushTasks;

// Creates the new tasks at a provider and then sends the edits and deletions of the tasks it holds.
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
        return push.Run(
            () => command.New ? Create(provider, push, ct) : Task.CompletedTask,
            () => Update(provider, push, ct)
        );
    }

    private async Task Create(IPlanningProvider provider, ProviderPush push, CancellationToken ct)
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
            var listExternal = await ListAt(db, provider, row.ListId, ct);
            string? parentExternal = null;
            if (row.ParentId != null)
            {
                parentExternal = await db
                    .Tasks.Where(item =>
                        item.Id == row.ParentId && item.Provider == provider.Id && item.ExternalEtag != null
                    )
                    .Select(item => item.ExternalId)
                    .FirstOrDefaultAsync(ct);
            }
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

    private async Task Update(IPlanningProvider provider, ProviderPush push, CancellationToken ct)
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
            .OrderBy(row => row.UpdatedUtc)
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
            if (await ListAt(db, provider, row.ListId, ct) is not { } listExternal)
            {
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            var etag = row.ExternalEtag ?? "";
            try
            {
                if (row.DeletedUtc != null)
                {
                    await provider.DeleteTask(row.ExternalId!, listExternal, etag, ct);
                }
                else
                {
                    etag = await provider.PushTask(
                        new(
                            row.ExternalId!,
                            listExternal,
                            etag,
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
                        await provider.ReadTask(row.ExternalId!, listExternal, ct) is { } held
                            ? PlanningJson.Write(held)
                            : null,
                    ct
                );
                continue;
            }
            await push.Settle(SyncQueues.Task, id, row.Version, etag, truncated, ct);
        }
    }

    private static Task<string?> ListAt(
        PlanningDbContext db,
        IPlanningProvider provider,
        Guid listId,
        CancellationToken ct
    ) =>
        db
            .TaskLists.Where(item => item.Id == listId && item.Provider == provider.Id)
            .Select(item => item.ExternalId)
            .FirstOrDefaultAsync(ct);
}
