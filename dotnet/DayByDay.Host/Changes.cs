using DayByDay.Security;
using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace DayByDay.Host;

public sealed class Changes(Vault vault) : Hub
{
    public override Task OnConnectedAsync()
    {
        var token = vault.Authorize(Context.GetHttpContext()!.Request.Cookies[SessionController.Cookie]);
        var context = Context;
        var registration = token.Register(context.Abort);
        context.ConnectionAborted.Register(registration.Dispose);
        return base.OnConnectedAsync();
    }
}

public sealed class Watchdog(Vault vault, NpgsqlDataSource db, IHubContext<Changes> hub, TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var close = db.CreateCommand("delete from operations.locks");
                if (await close.ExecuteNonQueryAsync(ct) > 0)
                {
                    vault.Lock();
                    continue;
                }
                if (!vault.Active)
                    continue;
                await using var conn = await db.OpenConnectionAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);
                await using var q = new NpgsqlCommand("delete from planning.outbox where id in (select id from planning.outbox order by created_utc,id limit 50) returning item_id", conn);
                await using (var rows = await q.ExecuteReaderAsync(ct))
                {
                    while (await rows.ReadAsync(ct))
                        await hub.Clients.All.SendAsync("changed", "planning", rows.GetGuid(0), ct);
                }
                await tx.CommitAsync(ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested) { vault.Lock(); }
        }
    }
}
