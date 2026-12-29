using DayByDay.Common.Infrastructure.Storage.Extensions;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Service;
using DayByDay.Security.Business.Session.Admin;
using DayByDay.Security.Business.Session.Admin.Abstractions;
using DayByDay.Security.Business.Session.Admin.Service;
using DayByDay.Security.Business.Session.Encryption;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Service;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Integrations.Service;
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
        // The variables an admin saves replace the environment's. The options read them every time, so a change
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
        // The installation key opens the keys of the users, their files and the access to their connected accounts.
        services.TryAddSingleton(GrantCipher.FromEnvironment());
        services.AddSingleton<UserKeys>();
        services.AddSingleton<IUserKeys>(provider => provider.GetRequiredService<UserKeys>());
        services.AddSingleton<IFileVault, FileVault>();
        services.AddSingleton<ILookupDigest, LookupDigest>();
        services.AddSingleton<IUserDataSealer, ActivitySealer>();
        services.AddScoped<IEncryptionService, EncryptionService>();
        // A request sees only its own user's activity.
        services.AddScoped(provider =>
        {
            var db = provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>().CreateDbContext();
            db.UserScope = provider.GetRequiredService<ICurrentUser>().UserId;
            return db;
        });
        services.TryAddSingleton<IUserDirectory, UserDirectory>();
        services.AddSingleton<IIntegrationVault>(provider => new IntegrationVault(
            provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<GrantCipher>()
        ));
        services.AddSingleton<AccountProviders>();
        services.AddSingleton<ProviderTokens>();
        services.AddSingleton<ConsentAttempts>();
        services.AddScoped<IIntegrationService, IntegrationService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddSingleton<AdminCounts>();
        // A request acts for the signed-in user.
        services.AddScoped<ActingUser>();
        services.AddScoped<ICurrentUser, RequestUser>();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        return services
            .AddSecurityPersistence()
            .AddHttpContextAccessor()
            .AddScoped<IChangeLog, ChangeLog>()
            .AddSingleton<IUserDocuments>(provider => new UserDocuments(
                provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>(),
                provider.GetRequiredService<TimeProvider>()
            ))
            .AddScoped<IMcpIdempotencyService, McpIdempotencyService>()
            .AddScoped<IMcpAccessService, McpAccessService>()
            .AddScoped<IOAuthService, OAuthService>()
            .AddScoped<IActivityService, ActivityService>();
    }
}
