using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

internal sealed class UserDirectory(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    UserOptions options
) : IUserDirectory
{
    // Held while an account is created or an admin is demoted, disabled or removed, so counts cannot be raced.
    internal const long Lock = 7443004;

    public async Task<UserProfile?> Find(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db
            .Users.AsNoTracking()
            .Where(user => user.Id == userId && user.DisabledUtc == null)
            .Select(user => new UserProfile(user.Email, user.Role))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<Guid> SignIn(string provider, string subject, string email, CancellationToken ct)
    {
        email = email.Trim().ToLowerInvariant();
        if (subject.Length is 0 or > 255 || email.Length is 0 or > 320)
        {
            throw ApiErrorException.Denied;
        }
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db
            .UserIdentities.Where(row => row.Provider == provider && row.Subject == subject)
            .Join(db.Users, row => row.UserId, user => user.Id, (_, user) => user)
            .SingleOrDefaultAsync(ct);
        if (user == null)
        {
            return await Create(db, provider, subject, email, now, ct);
        }
        if (user.DisabledUtc != null)
        {
            throw ApiErrorException.Denied;
        }
        user.LastSeenUtc = now;
        // The provider may report a new address. Keep the old one when someone else already uses it here.
        if (user.Email != email && !await db.Users.AnyAsync(other => other.Email == email, ct))
        {
            user.Email = email;
        }
        await db.SaveChangesAsync(ct);
        return user.Id;
    }

    private async Task<Guid> Create(
        SecurityDbContext db,
        string provider,
        string subject,
        string email,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        if (!options.SignupOpen)
        {
            throw ApiErrorException.Denied;
        }
        // Count and insert under one lock, so a burst of sign-ups cannot slip past the limits together.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.AcquireLock(Lock, ct);
        // An email that belongs to someone is never taken over through another account or provider.
        if (await db.Users.AnyAsync(user => user.Email == email, ct))
        {
            throw ApiErrorException.Denied;
        }
        await CheckLimits(db, now, ct);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            Role = UserRoles.User,
            CreatedUtc = now,
            LastSeenUtc = now,
        };
        db.Users.Add(user);
        db.UserIdentities.Add(
            new UserIdentityEntry
            {
                Provider = provider,
                Subject = subject,
                UserId = user.Id,
                CreatedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return user.Id;
    }

    // A full installation or a burst of new accounts refuses only newcomers. Removing an account frees a place.
    private async Task CheckLimits(SecurityDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        if (options.MaxUsers > 0 && await db.Users.CountAsync(ct) >= options.MaxUsers)
        {
            throw new ApiErrorException("signup_full", 403);
        }
        var since = now.AddHours(-1);
        if (
            options.SignupsPerHour > 0
            && await db.Users.CountAsync(user => user.CreatedUtc > since, ct) >= options.SignupsPerHour
        )
        {
            throw new ApiErrorException("signup_limited", 429);
        }
    }
}
