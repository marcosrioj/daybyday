using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Extensions;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Service;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Operations.Business.Backup.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBackupBusiness(this IServiceCollection services)
    {
        services.AddSingleton<BackupGate>();
        services.AddSingleton<IUserWork>(provider => provider.GetRequiredService<BackupGate>());
        services.AddObjectStorage();
        services.TryAddSingleton<ICurrentUser, OwnerUser>();
        // Each request lists, saves and restores the archives of the user it acts for.
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddSingleton(provider => new MemberLimits(provider.GetRequiredService<IVariables>()));
        services.AddScoped(provider =>
        {
            var user = provider.GetRequiredService<ICurrentUser>().UserId;
            var limit = provider.GetRequiredService<MemberLimits>().Backups;
            return new BackupFiles(
                provider.GetRequiredService<IObjectStore>(),
                user,
                provider.GetRequiredService<TimeProvider>(),
                UserRoles.IsOwner(user) || limit is 0 or > BackupFiles.MaxStored
                    ? BackupFiles.MaxStored
                    : limit,
                // Only a member who is held to a lower limit gives up their oldest archive to a restore.
                !UserRoles.IsOwner(user) && limit is > 0 and <= BackupFiles.MaxStored
            );
        });
        services.AddSingleton<IUserDataEraser, BackupEraser>();
        services.AddSingleton<IStorageArea, BackupArea>();
        services.AddScoped<BackupConfiguration>();
        services.AddScoped<BackupDatabase>();
        services.AddScoped<IBackupService, BackupService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<BackupService>());
    }
}
