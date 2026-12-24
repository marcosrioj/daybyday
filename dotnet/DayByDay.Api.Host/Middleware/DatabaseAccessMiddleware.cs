using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Business.Session.Users;

namespace DayByDay.Api.Host.Middleware;

// Every signed-in API request holds a lease for the user it acts for, so a restore or a new key of that user waits for it
// and no request of that user crosses the swap of their rows. The work of one user never holds another user's requests.
// A request that is not signed in (sign-in itself, a calendar notification that only asks for a later pull) touches no
// row that these replace, so it is never held back. A mail notification names its mailbox only in its body, so the mail
// handler takes the lease for that user itself.
public sealed class DatabaseAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, BackupGate gate)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api/backups"))
        {
            try
            {
                await next(context);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new ApiErrorException("backup_unavailable", 503);
            }
            return;
        }

        if (
            !path.StartsWithSegments("/api")
            || path.StartsWithSegments("/api/mail/push")
            // Removing an account or changing its key pauses that user's work and would wait for this very request if it
            // held a lease.
            || path.StartsWithSegments("/api/account/removal")
            || path.StartsWithSegments("/api/encryption/key")
            || RequestUser.Of(context.User) is not { } user
        )
        {
            await next(context);
            return;
        }
        using var request = gate.Enter(user);
        await next(context);
    }
}
