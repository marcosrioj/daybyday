using System.Security.Claims;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Security.Business.Session.Users;

// The user a request acts for, read from the signed-in session or the MCP principal. Code outside a request
// (the sync worker, a migration) has no session and acts for the owner. A request that is signed in without a
// user ID is refused rather than treated as the owner.
public sealed class RequestUser(IHttpContextAccessor http, ActingUser acting) : ICurrentUser
{
    public const string Claim = "uid";

    public Guid UserId
    {
        get
        {
            if (acting.Id is { } background)
            {
                return background;
            }
            var user = http.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return OwnerUser.OwnerId;
            }
            return Guid.TryParse(user.FindFirstValue(Claim), out var id) && id != Guid.Empty
                ? id
                : throw ApiErrorException.Denied;
        }
    }
}
