using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users.Commands.SetUserDisabled;

// A disabled user keeps their data but cannot sign in, and every session and token ends at once.
internal sealed class SetUserDisabledCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    IUserSessions sessions,
    IChangeLog log
) : IRequestHandler<SetUserDisabledCommand, bool>
{
    public async Task<bool> Handle(SetUserDisabledCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (command.Disabled)
        {
            await AdminSeats.Release(db, command.Id, ct);
        }
        var now = clock.GetUtcNow();
        var user = await db.Users.Where(row => row.Id == command.Id).SingleOrDefaultAsync(ct);
        if (user == null)
        {
            throw new ApiErrorException("user_missing", 404);
        }
        var was = user.DisabledUtc != null;
        user.DisabledUtc = command.Disabled ? now : null;
        if (command.Disabled)
        {
            // Close every OAuth connection too, so an assistant cannot keep acting for them.
            await db
                .OAuthGrants.Where(grant => grant.UserId == user.Id && grant.RevokedUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(grant => grant.RevokedUtc, now), ct);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (command.Disabled)
        {
            sessions.RevokeUser(user.Id);
        }
        if (was != command.Disabled)
        {
            await log.Record(
                "user_access",
                $"user={command.Id:D}",
                new FieldChange("access", was ? "blocked" : "allowed", was ? "allowed" : "blocked")
            );
        }
        return true;
    }
}
