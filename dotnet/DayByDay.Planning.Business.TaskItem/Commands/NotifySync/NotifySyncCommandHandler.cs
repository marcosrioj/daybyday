using System.Security.Cryptography;
using System.Text;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.NotifySync;

// A notification from a provider asks for an early pull. It carries no data and changes nothing by itself. The channel,
// found by its ID and proved by its secret token, names the user and the provider.
internal sealed class NotifySyncCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    TimeProvider clock
) : IRequestHandler<NotifySyncCommand, bool>
{
    public async Task<bool> Handle(NotifySyncCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var channel = await db
            .SyncChannels.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == command.ChannelId, ct);
        var now = clock.GetUtcNow();
        if (
            channel == null
            || channel.ExpiresUtc <= now
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(channel.TokenHash),
                Encoding.ASCII.GetBytes(SyncRules.TokenHash(command.Token))
            )
        )
        {
            return false;
        }
        // The provider says "sync" once, when the channel opens. Nothing changed yet.
        if (command.State != "sync")
        {
            await SyncCursors.Put(
                db,
                channel.UserId,
                channel.Provider,
                SyncCursors.PullRequested,
                now.ToString("O"),
                now,
                ct
            );
            await db.SaveChangesAsync(ct);
        }
        return true;
    }
}
