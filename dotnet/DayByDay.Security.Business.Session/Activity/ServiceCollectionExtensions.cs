using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Service;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Business.Session.Activity;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddActivityBusiness(this IServiceCollection services) =>
        services
            .AddSecurityPersistence()
            .AddHttpContextAccessor()
            .AddScoped<IChangeLog, ChangeLog>()
            .AddSingleton(new McpKeyStore(Environment.GetEnvironmentVariable("DAY_MCP_DIR") ?? "/run/mcp"))
            .AddSingleton(
                new McpIdempotencyStore(Environment.GetEnvironmentVariable("DAY_MCP_DIR") ?? "/run/mcp")
            )
            .AddScoped<IMcpAccessService, McpAccessService>()
            .AddScoped<IActivityService, ActivityService>();
}
