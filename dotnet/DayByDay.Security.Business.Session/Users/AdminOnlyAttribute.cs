using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Business.Session.Users;

// Lets only an admin through. The role is read from the database each time, so a change applies to the next request.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AdminOnlyAttribute : Attribute, IAsyncAuthorizationFilter
{
    public Task OnAuthorizationAsync(AuthorizationFilterContext context) => Check(context.HttpContext);

    public static async Task Check(HttpContext context)
    {
        var services = context.RequestServices;
        var profile = await services
            .GetRequiredService<IUserDirectory>()
            .Find(services.GetRequiredService<ICurrentUser>().UserId, context.RequestAborted);
        if (profile?.Role != UserRoles.Admin)
        {
            throw new ApiErrorException("admin_only", StatusCodes.Status403Forbidden);
        }
    }
}
