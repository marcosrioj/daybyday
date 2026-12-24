using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.ReserveIdempotencyKey;

internal sealed class ReserveIdempotencyKeyCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    IUserKeys keys,
    TimeProvider clock
) : IRequestHandler<ReserveIdempotencyKeyCommand, string?>
{
    public async Task<string?> Handle(ReserveIdempotencyKeyCommand command, CancellationToken ct)
    {
        var owner = user.UserId;
        var name = McpIdempotencyRules.Stored(command.Key);
        try
        {
            // The digest covers the whole request, with the text of a question. Made with the key of the user, a copy of
            // the database cannot even confirm a guess about that text.
            var key = await keys.Get(owner, ct);
            var hash = key?.Digest(command.Hash, "idempotency.request") ?? command.Hash;
            await using var db = await factory.CreateDbContextAsync(ct);
            var now = clock.GetUtcNow();
            await MakeRoom(db, owner, now, ct);
            // An update from before keys were digested restarts DayByDay, which can interrupt a call that is then repeated.
            if (await Find(db, owner, command.Key, ct) is { } interrupted)
            {
                return McpIdempotencyRules.Replay(interrupted, command.Action, hash);
            }
            db.McpIdempotency.Add(
                new McpIdempotencyEntry
                {
                    UserId = owner,
                    Key = name,
                    Action = command.Action,
                    Hash = hash,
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
            var earlier = await Find(db, owner, name, ct) ?? throw McpIdempotencyRules.Unavailable;
            return McpIdempotencyRules.Replay(earlier, command.Action, hash);
        }
        catch (Exception error) when (McpIdempotencyRules.StorageFailed(error))
        {
            throw McpIdempotencyRules.Unavailable;
        }
    }

    private static Task<McpIdempotencyEntry?> Find(
        SecurityDbContext db,
        Guid owner,
        string key,
        CancellationToken ct
    ) =>
        db
            .McpIdempotency.AsNoTracking()
            .SingleOrDefaultAsync(row => row.UserId == owner && row.Key == key, ct);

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
