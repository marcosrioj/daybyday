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
    public bool SignupOpen => options.SignupOpen;

    public async Task<bool> OwnsSubject(Guid userId, string subject, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Users.AnyAsync(
            user => user.Id == userId && user.GoogleSubject == subject && user.DisabledUtc == null,
            ct
        );
    }

    public async Task<Guid> SignIn(string subject, string email, bool owner, CancellationToken ct)
    {
        email = email.Trim().ToLowerInvariant();
        if (subject.Length is 0 or > 255 || email.Length is 0 or > 320)
        {
            throw ApiErrorException.Denied;
        }
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        if (owner)
        {
            var row = await db.Users.Where(user => user.Id == OwnerUser.OwnerId).SingleOrDefaultAsync(ct);
            if (row == null)
            {
                db.Users.Add(
                    new UserEntry
                    {
                        Id = OwnerUser.OwnerId,
                        GoogleSubject = subject,
                        Email = email,
                        Role = UserRoles.Owner,
                        CreatedUtc = now,
                        LastSeenUtc = now,
                    }
                );
            }
            else
            {
                // The first sign-in pinned the owner's Google subject. The same address with another subject is not the
                // owner, so a reused or taken-over address never becomes the owner.
                if (row.GoogleSubject != subject)
                {
                    throw new ApiErrorException("google_consent_invalid");
                }
                row.Email = email;
                row.LastSeenUtc = now;
                row.DisabledUtc = null;
            }
            await db.SaveChangesAsync(ct);
            return OwnerUser.OwnerId;
        }

        var member = await db.Users.Where(user => user.GoogleSubject == subject).SingleOrDefaultAsync(ct);
        if (member == null)
        {
            // Closed sign-up denies an unknown person. An email that belongs to someone else is never taken over.
            if (!options.SignupOpen || await db.Users.AnyAsync(user => user.Email == email, ct))
            {
                throw ApiErrorException.Denied;
            }
            // Count and insert under one lock, so a burst of sign-ups cannot slip past the limits together.
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.AcquireLock(7443004, ct);
            await CheckLimits(db, now, ct);
            member = new UserEntry
            {
                Id = Guid.NewGuid(),
                GoogleSubject = subject,
                Email = email,
                Role = UserRoles.Member,
                CreatedUtc = now,
            };
            db.Users.Add(member);
            member.LastSeenUtc = now;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return member.Id;
        }
        else if (member.DisabledUtc != null || member.Role != UserRoles.Member)
        {
            throw ApiErrorException.Denied;
        }
        member.LastSeenUtc = now;
        member.Email = email;
        await db.SaveChangesAsync(ct);
        return member.Id;
    }

    // A full installation or a burst of new accounts refuses only newcomers. Removing a member frees a place.
    private async Task CheckLimits(SecurityDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        if (
            options.MaxMembers > 0
            && await db.Users.CountAsync(user => user.Role == UserRoles.Member, ct) >= options.MaxMembers
        )
        {
            throw new ApiErrorException("signup_full", 403);
        }
        var since = now.AddHours(-1);
        if (
            options.SignupsPerHour > 0
            && await db.Users.CountAsync(user => user.Role == UserRoles.Member && user.CreatedUtc > since, ct)
                >= options.SignupsPerHour
        )
        {
            throw new ApiErrorException("signup_limited", 429);
        }
    }
}
