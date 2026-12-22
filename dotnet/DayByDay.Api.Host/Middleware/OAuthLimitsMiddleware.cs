using DayByDay.Api.Host.Configuration;
using HostServices = DayByDay.Api.Host.Extensions.ServiceCollectionExtensions;

namespace DayByDay.Api.Host.Middleware;

// Applies the address and client limits of the public OAuth routes just before the host's own limiter, which then
// enforces the general ceiling. See OAuthRateLimits for the three limits and their order.
internal static class OAuthLimitsMiddleware
{
    public static async Task Apply(HttpContext context, RequestDelegate next)
    {
        if (OAuthRateLimits.Applies(context))
        {
            var refused = await context
                .RequestServices.GetRequiredService<OAuthRateLimits>()
                .Refuse(context, context.RequestServices.GetRequiredService<McpIngress>());
            if (refused is var (limit, seconds))
            {
                await HostServices.WriteRateLimited(context, seconds, limit, context.RequestAborted);
                return;
            }
        }
        await next(context);
    }
}
