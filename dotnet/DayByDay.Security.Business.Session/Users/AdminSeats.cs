using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

// The installation always keeps an admin who can sign in. The check and the change that follows it run in one
// transaction under a lock, so two admins cannot remove each other at the same moment.
internal static class AdminSeats
{
    // Held while an account is created or an admin is demoted, disabled or removed, so counts cannot be raced.
    internal const long Lock = 7443004;

    public static async Task Release(SecurityDbContext db, Guid userId, CancellationToken ct)
    {
        await db.AcquireLock(Lock, ct);
        var admins = db.Users.Where(user => user.Role == UserRoles.Admin && user.DisabledUtc == null);
        if (
            await admins.AnyAsync(user => user.Id == userId, ct)
            && !await admins.AnyAsync(user => user.Id != userId, ct)
        )
        {
            throw new ApiErrorException("last_admin", 409);
        }
    }
}
