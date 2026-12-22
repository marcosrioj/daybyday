using DayByDay.Api.Host.Configuration;
using HostServices = DayByDay.Api.Host.Extensions.ServiceCollectionExtensions;

namespace DayByDay.Api.Host.Middleware;

// Learns which address a request counts against, which the host's own limiter cannot wait for, and applies the address
// and client limits of the public OAuth routes. The host's limiter runs next and enforces the rest. See OAuthRateLimits.
internal static class ClientLimitsMiddleware
{
    private const string Item = "DayByDay.ClientAddress";

    public static string Address(HttpContext context) => context.Items[Item] as string ?? "unknown";

    public static async Task Apply(HttpContext context, RequestDelegate next)
    {
        var ingress = context.RequestServices.GetRequiredService<McpIngress>();
        context.Items[Item] = await ingress.ClientAddress(context);
        if (OAuthRateLimits.Applies(context))
        {
            var refused = await context
                .RequestServices.GetRequiredService<OAuthRateLimits>()
                .Refuse(context, Address(context));
            if (refused is var (limit, seconds))
            {
                await HostServices.WriteRateLimited(context, seconds, limit, context.RequestAborted);
                return;
            }
        }
        await next(context);
    }
}
