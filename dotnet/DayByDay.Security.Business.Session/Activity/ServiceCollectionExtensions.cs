using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Service;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Service;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Security.Business.Session.Activity;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddActivityBusiness(this IServiceCollection services)
    {
        // The sign-in settings are read once. A test or the host can register its own before this runs.
        services.TryAddSingleton(OAuthOptions.FromEnvironment());
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        return services
            .AddSecurityPersistence()
            .AddHttpContextAccessor()
            .AddScoped<IChangeLog, ChangeLog>()
            .AddSingleton(
                new McpKeyStore(
                    Environment.GetEnvironmentVariable("DAY_MCP_DIR") ?? "/run/mcp",
                    OAuthOptions.FromEnvironment().StaticKeyEnabled
                )
            )
            .AddSingleton(
                new McpIdempotencyStore(Environment.GetEnvironmentVariable("DAY_MCP_DIR") ?? "/run/mcp")
            )
            .AddScoped<IMcpAccessService, McpAccessService>()
            .AddScoped<IOAuthService, OAuthService>()
            .AddScoped<IActivityService, ActivityService>();
    }
}
