using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

internal sealed class UserDirectory(IDbContextFactory<SecurityDbContext> factory) : IUserDirectory
{
    public async Task<UserProfile?> Find(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db
            .Users.AsNoTracking()
            .Where(user => user.Id == userId && user.DisabledUtc == null)
            .Select(user => new UserProfile(user.Email, user.Role))
            .SingleOrDefaultAsync(ct);
    }
}
