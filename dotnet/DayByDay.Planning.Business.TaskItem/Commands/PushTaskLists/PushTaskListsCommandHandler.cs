using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushTaskLists;

// Sends the renamed task lists to a provider. A list deleted here waits for DeleteProviderLists, which runs after its tasks
// were sent.
internal sealed class PushTaskListsCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    SyncOptions options
) : IRequestHandler<PushTaskListsCommand, SyncStepResult>
{
    private Guid UserId => user.UserId;

    public Task<SyncStepResult> Handle(PushTaskListsCommand command, CancellationToken ct)
    {
        var provider = command.Provider;
        var push = new ProviderPush(factory, UserId, provider, clock.GetUtcNow());
        return push.Run(
            () => Rename(provider, push, ct),
            () => command.New ? Create(provider, push, ct) : Task.CompletedTask
        );
    }

    private async Task Rename(IPlanningProvider provider, ProviderPush push, CancellationToken ct)
    {
        await using var list = await factory.CreateDbContextAsync(ct);
        var rows = await list
            .TaskLists.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.Provider == provider.Id
                && row.SyncState == SyncStates.PendingPush
                && row.ExternalId != null
                && row.DeletedUtc == null
            )
            .OrderBy(row => row.UpdatedUtc)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var row in rows)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var (entry, due) = await push.Gate(db, SyncQueues.List, row.Id, ct);
            if (!due)
            {
                continue;
            }
            try
            {
                await provider.RenameList(row.ExternalId!, row.Title, ct);
            }
            catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
            {
                push.Retry(db, SyncQueues.List, row.Id, entry, error.Message);
                await db.SaveChangesAsync(ct);
                continue;
            }
            await push.Settle(SyncQueues.List, row.Id, row.Version, null, false, ct);
        }
    }

    private async Task Create(IPlanningProvider provider, ProviderPush push, CancellationToken ct)
    {
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .TaskLists.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.ExternalId == null
                && row.DeletedUtc == null
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.CreatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .TaskLists.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { ExternalId: null, DeletedUtc: null } || !SyncRules.Creatable(row.SyncState))
            {
                continue;
            }
            if (!(await push.Gate(db, SyncQueues.List, id, ct)).Due)
            {
                continue;
            }
            string externalId;
            try
            {
                externalId = await provider.CreateList(row.Title, ct);
            }
            catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
            {
                await push.Refused(SyncQueues.List, id, error, ct);
                continue;
            }
            await push.Link(SyncQueues.List, id, row.Version, externalId, null, false, ct);
        }
    }
}
