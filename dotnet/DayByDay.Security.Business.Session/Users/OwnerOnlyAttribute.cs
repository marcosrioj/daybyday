using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DayByDay.Security.Business.Session.Users;

// For settings that belong to the installation: the Google client, mail, OpenAI, backups and users.
// A member gets 403 owner_only and nothing runs.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class OwnerOnlyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) as ICurrentUser;
        if (user == null || !UserRoles.IsOwner(user.UserId))
        {
            throw new ApiErrorException("owner_only", StatusCodes.Status403Forbidden);
        }
    }
}
