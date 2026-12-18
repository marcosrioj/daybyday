using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using DayByDay.Security;
using MediatR;
using Npgsql;

namespace DayByDay.Operations.Worker.Business.Watchdog.Commands.ProcessTick;

internal sealed class WatchdogProcessTickCommandHandler(
    Vault vault, NpgsqlDataSource db, IPlanningChangePublisher publisher)
    : IRequestHandler<WatchdogProcessTickCommand>
{
    public async Task Handle(WatchdogProcessTickCommand request, CancellationToken ct)
    {
        try
        {
            await using var close = db.CreateCommand("delete from operations.locks");
            if (await close.ExecuteNonQueryAsync(ct) > 0)
                vault.Lock();
            else if (vault.Active)
                await PublishPendingChanges(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Never leave the vault open when a lock request cannot be checked.
            vault.Lock();
        }
    }

    private async Task PublishPendingChanges(CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("""
            delete from planning.outbox where id in
                (select id from planning.outbox order by created_utc,id limit 50)
            returning item_id
            """, connection);
        await using (var rows = await command.ExecuteReaderAsync(ct))
        {
            while (await rows.ReadAsync(ct))
                await publisher.Publish(rows.GetGuid(0), ct);
        }
        // Failed broadcasts roll back the batch. Clients tolerate duplicate notifications.
        await transaction.CommitAsync(ct);
    }
}
