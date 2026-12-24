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
        // Each request lists, saves and restores the archives of the user it acts for.
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddSingleton(provider => new UserLimits(provider.GetRequiredService<IVariables>()));
        services.AddScoped(provider =>
        {
            var user = provider.GetRequiredService<ICurrentUser>().UserId;
            var limit = provider.GetRequiredService<UserLimits>().Backups;
            return new BackupFiles(
                provider.GetRequiredService<IObjectStore>(),
                provider.GetRequiredService<IFileVault>(),
                user,
                provider.GetRequiredService<TimeProvider>(),
                limit is 0 or > BackupFiles.MaxStored ? BackupFiles.MaxStored : limit
            );
        });
        services.AddSingleton<IUserDataEraser, BackupEraser>();
        services.AddSingleton<IUserDataSealer, BackupSealer>();
        services.AddSingleton<IStorageArea, BackupArea>();
        services.AddScoped<BackupConfiguration>();
        services.AddScoped<BackupCapture>();
        services.AddScoped<IBackupService, BackupService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<BackupService>());
    }
}
