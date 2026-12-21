using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users.Commands.RemoveUser;

// Removes a member and everything they own. Each module erases its own data, so a module that stores user
// data without an eraser is caught by a test. The user row goes last, so a failed erase can be retried.
internal sealed class RemoveUserCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    IEnumerable<IUserDataEraser> erasers,
    IUserSessions sessions,
    TimeProvider clock
) : IRequestHandler<RemoveUserCommand, bool>
{
    public async Task<bool> Handle(RemoveUserCommand command, CancellationToken ct)
    {
        if (UserRoles.IsOwner(command.Id))
        {
            throw new ApiErrorException("owner_cannot_be_changed", 409);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Users.AnyAsync(row => row.Id == command.Id, ct))
        {
            throw new ApiErrorException("user_missing", 404);
        }
        // Block access first: sessions and OAuth connections end before any data is deleted.
        await db
            .Users.Where(row => row.Id == command.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.DisabledUtc, clock.GetUtcNow()), ct);
        sessions.RevokeUser(command.Id);
        foreach (var eraser in erasers)
        {
            await eraser.Erase(command.Id, ct);
        }
        await db.Users.Where(row => row.Id == command.Id).ExecuteDeleteAsync(ct);
        return true;
    }
}
