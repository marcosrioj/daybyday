using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Service;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Service;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Business.Session.Users.Service;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Security.Business.Session.Activity;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddActivityBusiness(this IServiceCollection services)
    {
        // The sign-in settings are read once. A test or the host can register its own before this runs.
        services.TryAddSingleton(OAuthOptions.FromEnvironment());
        services.TryAddSingleton(UserOptions.FromEnvironment());
        services.AddSingleton<IUserDataEraser, UserEraser>();
        // A request sees only its own user's activity.
        services.AddScoped(provider =>
        {
            var db = provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>().CreateDbContext();
            db.UserScope = provider.GetRequiredService<ICurrentUser>().UserId;
            return db;
        });
        services.TryAddSingleton<IUserDirectory, UserDirectory>();
        services.AddSingleton<IGoogleGrantVault>(provider => new GoogleGrantVault(
            new Lazy<IDbContextFactory<SecurityDbContext>>(
                provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>
            ),
            provider.GetRequiredService<TimeProvider>()
        ));
        services.AddSingleton<IOpenAiKeyVault>(provider => new OpenAiKeyVault(
            new Lazy<IDbContextFactory<SecurityDbContext>>(
                provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>
            ),
            provider.GetRequiredService<TimeProvider>()
        ));
        services.AddScoped<IUserService, UserService>();
        // A request acts for the signed-in user. This replaces the owner-only default of the planning feature.
        services.AddScoped<ActingUser>();
        services.Replace(ServiceDescriptor.Scoped<ICurrentUser, RequestUser>());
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
