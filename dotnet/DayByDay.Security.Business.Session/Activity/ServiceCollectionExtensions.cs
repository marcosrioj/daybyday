using DayByDay.Common.Infrastructure.Storage.Extensions;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Service;
using DayByDay.Security.Business.Session.Admin;
using DayByDay.Security.Business.Session.Admin.Abstractions;
using DayByDay.Security.Business.Session.Admin.Service;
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
        // The variables the owner saves in Admin replace the environment's. The options read them every time, so a change
        // applies without a restart. A test can register its own options before this runs.
        services.AddObjectStorage();
        services.TryAddSingleton(provider => new DatabaseVariables(
            provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>(),
            provider.GetRequiredService<TimeProvider>()
        ));
        services.Replace(
            ServiceDescriptor.Singleton<IVariables>(provider =>
                provider.GetRequiredService<DatabaseVariables>()
            )
        );
        services.TryAddSingleton(provider =>
            OAuthOptions.FromEnvironment(provider.GetRequiredService<IVariables>())
        );
        services.TryAddSingleton(provider => new UserOptions(provider.GetRequiredService<IVariables>()));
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
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddSingleton<AdminCounts>();
        // A request acts for the signed-in user. This replaces the owner-only default of the planning feature.
        services.AddScoped<ActingUser>();
        services.Replace(ServiceDescriptor.Scoped<ICurrentUser, RequestUser>());
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        return services
            .AddSecurityPersistence()
            .AddHttpContextAccessor()
            .AddScoped<IChangeLog, ChangeLog>()
            .AddSingleton<IUserDocuments>(provider => new UserDocuments(
                provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>(),
                provider.GetRequiredService<TimeProvider>()
            ))
            .AddSingleton(provider => new McpKeyStore(provider.GetRequiredService<IUserDocuments>(), () =>
                provider.GetRequiredService<OAuthOptions>().StaticKeyEnabled
            ))
            .AddSingleton<IMcpIdempotencyRecords>(provider => new McpIdempotencyRecords(
                provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>()
            ))
            .AddSingleton(provider => new McpIdempotencyStore(
                provider.GetRequiredService<IMcpIdempotencyRecords>(),
                provider.GetRequiredService<TimeProvider>()
            ))
            .AddScoped<IMcpAccessService, McpAccessService>()
            .AddScoped<IOAuthService, OAuthService>()
            .AddScoped<IActivityService, ActivityService>();
    }
}
