using System.Security.Claims;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Middleware;

// Every signed-in API request holds a lease for the user it acts for, so a restore of that user waits for it and no
// request of that user crosses the swap of their rows. A restore of one user never touches another user's requests.
// A request that is not signed in (sign-in itself, a calendar notification that only asks for a later pull) touches no
// row a restore replaces, so it is never held back. A notice from Gmail names its mailbox only in its body, so the mail handler takes the lease for
// that user itself.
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
            // Removing an account pauses that user's work and would wait for this very request if it held a lease.
            || path.StartsWithSegments("/api/account/removal")
            || UserOf(context) is not { } user
        )
        {
            await next(context);
            return;
        }
        using var request = gate.Enter(user);
        await next(context);
    }

    // The user in the request's session or key. A request without a session is not signed in. A signed-in request whose
    // principal names no valid user is refused later when it asks who it acts for, and until then it counts for the
    // owner, so it can never cross a restore.
    internal static Guid? UserOf(HttpContext context) =>
        context.User.Identity?.IsAuthenticated != true ? null
        : Guid.TryParse(context.User.FindFirstValue(RequestUser.Claim), out var id) && id != Guid.Empty ? id
        : OwnerUser.OwnerId;
}
