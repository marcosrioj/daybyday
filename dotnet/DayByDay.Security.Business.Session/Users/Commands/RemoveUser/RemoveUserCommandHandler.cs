using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users.Commands.RemoveUser;

// Removes a user and everything they own. Each module erases its own data, so a module that stores user
// data without an eraser is caught by a test. The user row goes last, so a failed erase can be retried.
internal sealed class RemoveUserCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    IEnumerable<IUserDataEraser> erasers,
    IUserSessions sessions,
    TimeProvider clock,
    ICurrentUser actor,
    IChangeLog log,
    IUserWork? work = null
) : IRequestHandler<RemoveUserCommand, bool>
{
    public async Task<bool> Handle(RemoveUserCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Users.AnyAsync(row => row.Id == command.Id, ct))
        {
            throw new ApiErrorException("user_missing", 404);
        }
        // Block access first: sessions end and the connected accounts go, so the sync worker no longer lists this user
        // and cannot write planning rows back while the erasers run. A run already in flight is not interrupted.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await AdminSeats.Release(db, command.Id, ct);
            await db
                .Users.Where(row => row.Id == command.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.DisabledUtc, clock.GetUtcNow()), ct);
            await db.Integrations.Where(row => row.UserId == command.Id).ExecuteDeleteAsync(ct);
            await transaction.CommitAsync(ct);
        }
        sessions.RevokeUser(command.Id);
        // Stop what that user's work is doing and wait for it, so a sync run in flight cannot write rows after they
        // are erased. The hold lasts until the user row is gone. Without a gate (a test host) there is nothing to pause.
        using var paused = work == null ? null : await work.Pause(command.Id, ct);
        foreach (var eraser in erasers)
        {
            await eraser.Erase(command.Id, ct);
        }
        await db.Users.Where(row => row.Id == command.Id).ExecuteDeleteAsync(ct);
        // Someone who removes their own account leaves no activity to write in.
        if (actor.UserId != command.Id)
        {
            await log.Record(
                "user_remove",
                $"user={command.Id:D}",
                new FieldChange("account", "active", null)
            );
        }
        return true;
    }
}
