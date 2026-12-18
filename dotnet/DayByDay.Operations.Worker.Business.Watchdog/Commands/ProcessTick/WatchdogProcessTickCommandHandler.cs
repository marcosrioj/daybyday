using DayByDay.Operations.Common.Persistence.DbContext;
using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Operations.Worker.Business.Watchdog.Commands.ProcessTick;

internal sealed class WatchdogProcessTickCommandHandler(
    Vault vault,
    OperationsDbContext operations,
    PlanningDbContext planning,
    IPlanningChangePublisher publisher
) : IRequestHandler<WatchdogProcessTickCommand>
{
    public async Task Handle(WatchdogProcessTickCommand request, CancellationToken ct)
    {
        try
        {
            if (await operations.Locks.ExecuteDeleteAsync(ct) > 0)
            {
                vault.Lock();
            }
            else if (vault.Active)
            {
                await PublishPendingChanges(ct);
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Never leave the vault open when a lock request cannot be checked.
            vault.Lock();
        }
    }

    private async Task PublishPendingChanges(CancellationToken ct)
    {
        await using var transaction = await planning.Database.BeginTransactionAsync(ct);
        var batch = await planning
            .Outbox.AsNoTracking()
            .OrderBy(change => EF.Property<DateTimeOffset?>(change, "CreatedUtc"))
            .ThenBy(change => change.Id)
            .Take(50)
            .Select(change => new { change.Id, change.ItemId })
            .ToArrayAsync(ct);
        if (batch.Length == 0)
        {
            return;
        }

        var ids = batch.Select(change => change.Id).ToArray();
        var claimed = await planning.Outbox.Where(change => ids.Contains(change.Id)).ExecuteDeleteAsync(ct);
        // A competing worker claimed part of this batch. Roll back and select again on the next tick.
        if (claimed != batch.Length)
        {
            return;
        }

        foreach (var change in batch)
        {
            if (change.ItemId is not Guid itemId)
            {
                throw new InvalidOperationException("A planning notification has no item ID.");
            }

            await publisher.Publish(itemId, ct);
        }

        // Failed broadcasts roll back the batch. Clients tolerate duplicate notifications.
        await transaction.CommitAsync(ct);
    }
}
