using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.AbandonIdempotencyKey;

internal sealed class AbandonIdempotencyKeyCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user
) : IRequestHandler<AbandonIdempotencyKeyCommand, bool>
{
    public async Task<bool> Handle(AbandonIdempotencyKeyCommand command, CancellationToken ct)
    {
        var owner = user.UserId;
        var name = McpIdempotencyRules.Stored(command.Key);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            // A key that already has a reply stays, because that call did run.
            return await db
                    .McpIdempotency.Where(row => row.UserId == owner && row.Key == name && row.Result == null)
                    .ExecuteDeleteAsync(ct) > 0;
        }
        catch (Exception error) when (McpIdempotencyRules.StorageFailed(error))
        {
            throw McpIdempotencyRules.Unavailable;
        }
    }
}
