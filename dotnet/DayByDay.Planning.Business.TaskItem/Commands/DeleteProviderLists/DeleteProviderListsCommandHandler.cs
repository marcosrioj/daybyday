using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteProviderLists;

// A list deleted here is deleted at the provider only after its tasks were pushed, and only when the provider holds no
// task in it that this app did not delete. Deleting a list there can delete its tasks, so a task added or kept there is
// never lost silently: the list becomes a conflict, and the user chooses.
internal sealed class DeleteProviderListsCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    SyncOptions options
) : IRequestHandler<DeleteProviderListsCommand, SyncStepResult>
{
    private Guid UserId => user.UserId;

    public Task<SyncStepResult> Handle(DeleteProviderListsCommand command, CancellationToken ct)
    {
        var push = new ProviderPush(factory, UserId, command.Provider, clock.GetUtcNow());
        return push.Run(() => Delete(command.Provider, command.Held, push, ct));
    }

    private async Task Delete(
        IPlanningProvider provider,
        ImportData held,
        ProviderPush push,
        CancellationToken ct
    )
    {
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .TaskLists.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.Provider == provider.Id
                && row.ExternalId != null
                && row.DeletedUtc != null
                && row.SyncState == SyncStates.PendingPush
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .TaskLists.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { DeletedUtc: not null, ExternalId: not null, SyncState: SyncStates.PendingPush })
            {
                continue;
            }
            var (entry, due) = await push.Gate(db, SyncQueues.List, id, ct);
            if (!due || await HoldsUnsentTasks(db, provider, held, row, ct))
            {
                continue;
            }
            try
            {
                var left = await provider.CountListTasks(row.ExternalId, ct);
                if (left > 0 && entry?.LastError != SyncRules.ForceDelete)
                {
                    await push.Conflict(
                        db,
                        SyncQueues.List,
                        id,
                        PlanningJson.Write(new { title = row.Title, tasks = left }),
                        SyncRules.ListNotEmpty,
                        ct
                    );
                    await db.SaveChangesAsync(ct);
                    push.Note(
                        $"A list deleted here still holds tasks in {provider.Name}, so it was not deleted there. Choose what to do with it."
                    );
                    continue;
                }
                await provider.DeleteList(row.ExternalId, ct);
            }
            catch (ApiErrorException error) when (error.Message == "task_missing")
            {
                // The provider no longer has the list, which is what the delete wanted.
            }
            catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
            {
                await push.Refused(SyncQueues.List, id, error, ct);
                continue;
            }
            await push.Settle(SyncQueues.List, id, row.Version, null, false, ct);
        }
    }

    // Its tasks are deleted or moved to another list first. One that still waits for its own push holds the list back.
    private Task<bool> HoldsUnsentTasks(
        PlanningDbContext db,
        IPlanningProvider provider,
        ImportData held,
        TaskListEntry list,
        CancellationToken ct
    )
    {
        var inside = held
            .Tasks.Where(task => task.ListId == list.ExternalId)
            .Select(task => task.Id)
            .ToArray();
        return db.Tasks.AnyAsync(
            item =>
                item.UserId == UserId
                && item.Provider == provider.Id
                && (item.ListId == list.Id || inside.Contains(item.ExternalId))
                && item.ExternalEtag != null
                && (item.SyncState == SyncStates.PendingPush || item.SyncState == SyncStates.Conflict),
            ct
        );
    }
}
