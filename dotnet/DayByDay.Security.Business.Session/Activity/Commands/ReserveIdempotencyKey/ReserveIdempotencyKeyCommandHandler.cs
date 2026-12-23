using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.ReserveIdempotencyKey;

internal sealed class ReserveIdempotencyKeyCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<ReserveIdempotencyKeyCommand, string?>
{
    public async Task<string?> Handle(ReserveIdempotencyKeyCommand command, CancellationToken ct)
    {
        var owner = user.UserId;
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var now = clock.GetUtcNow();
            await MakeRoom(db, owner, now, ct);
            db.McpIdempotency.Add(
                new McpIdempotencyEntry
                {
                    UserId = owner,
                    Key = command.Key,
                    Action = command.Action,
                    Hash = command.Hash,
                    CreatedUtc = now,
                }
            );
            try
            {
                await db.SaveChangesAsync(ct);
                return null;
            }
            catch (DbUpdateException)
            {
                // The primary key lets one call have the key, so of two at the same moment only one runs.
                db.ChangeTracker.Clear();
            }
            var earlier = await db
                .McpIdempotency.AsNoTracking()
                .SingleOrDefaultAsync(row => row.UserId == owner && row.Key == command.Key, ct)
                ?? throw McpIdempotencyRules.Unavailable;
            return McpIdempotencyRules.Replay(earlier, command.Action, command.Hash);
        }
        catch (Exception error) when (McpIdempotencyRules.StorageFailed(error))
        {
            throw McpIdempotencyRules.Unavailable;
        }
    }

    // Drops what is too old to count, and the user's oldest keys when they have too many.
    private static async Task MakeRoom(
        SecurityDbContext db,
        Guid owner,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var expired = now - McpIdempotencyRules.Retention;
        await db.McpIdempotency.Where(row => row.CreatedUtc <= expired).ExecuteDeleteAsync(ct);
        var own = db.McpIdempotency.Where(row => row.UserId == owner);
        var excess = await own.CountAsync(ct) - McpIdempotencyRules.MaxEntries + 1;
        if (excess > 0)
        {
            var oldest = own.OrderBy(row => row.CreatedUtc).Take(excess).Select(row => row.Key);
            await own.Where(row => oldest.Contains(row.Key)).ExecuteDeleteAsync(ct);
        }
    }
}
