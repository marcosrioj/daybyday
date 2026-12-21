using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Commands.RemoveUser;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users.Commands.RemoveAccount;

// A member removes their own account and everything they own, through the same erasers as the owner's removal.
// The owner's account is the installation and cannot be removed this way. The member confirms with their own email.
internal sealed class RemoveAccountCommandHandler(
    ICurrentUser user,
    IDbContextFactory<SecurityDbContext> factory,
    ISender sender
) : IRequestHandler<RemoveAccountCommand, bool>
{
    public async Task<bool> Handle(RemoveAccountCommand command, CancellationToken ct)
    {
        if (UserRoles.IsOwner(user.UserId))
        {
            throw new ApiErrorException("owner_cannot_be_changed", 409);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var email = await db
            .Users.AsNoTracking()
            .Where(row => row.Id == user.UserId)
            .Select(row => row.Email)
            .SingleOrDefaultAsync(ct);
        if (email == null)
        {
            throw new ApiErrorException("user_missing", 404);
        }
        if (!string.Equals(command.Request.Confirmation?.Trim(), email, StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiErrorException("invalid_confirmation", 422);
        }
        return await sender.Send(new RemoveUserCommand(user.UserId), ct);
    }
}
