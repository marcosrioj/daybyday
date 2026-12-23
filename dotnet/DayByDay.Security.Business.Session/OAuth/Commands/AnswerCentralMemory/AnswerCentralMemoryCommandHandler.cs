using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.AnswerCentralMemory;

// An answer counts once, for the form that this connection was sent in the last 15 minutes. A late or unasked one changes
// nothing, and the call that carried it still works.
internal sealed class AnswerCentralMemoryCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    ICurrentUser user
) : IRequestHandler<AnswerCentralMemoryCommand, bool>
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public async Task<bool> Handle(AnswerCentralMemoryCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var since = now - Window;
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The connection keeps the moment of the last question or answer. While that is the moment of a form, the form has
        // no answer yet, so of two answers at once the second finds nothing to change.
        var waiting = db.OAuthGrants.Where(row =>
            row.Id == command.ConnectionId
            && row.UserId == user.UserId
            && row.RevokedUtc == null
            && row.CentralMemoryAskedUtc >= since
            && db.OAuthAudit.Any(entry =>
                entry.UserId == row.UserId
                && entry.GrantId == row.Id
                && entry.TimeUtc == row.CentralMemoryAskedUtc
                && entry.Event == CentralMemory.Asked
                && entry.Detail == CentralMemory.ByForm
            )
        );
        var changed = await waiting.ExecuteUpdateAsync(
            set =>
                set.SetProperty(row => row.CentralMemory, command.Confirmed)
                    .SetProperty(row => row.CentralMemoryAskedUtc, now),
            ct
        );
        if (changed == 0)
        {
            return false;
        }
        var client = await db
            .OAuthGrants.Where(row => row.Id == command.ConnectionId)
            .Select(row => row.ClientId)
            .SingleAsync(ct);
        OAuthAudit.Add(
            db,
            now,
            CentralMemory.Answered(command.Confirmed),
            client,
            command.ConnectionId,
            user.UserId,
            CentralMemory.ByForm
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
