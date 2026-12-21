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
        var root = Environment.GetEnvironmentVariable("DAY_BACKUP_DIR") ?? "/run/backups";
        services.TryAddSingleton<ICurrentUser, OwnerUser>();
        // Each request lists, saves and restores the archives of the user it acts for.
        services.AddScoped(provider => new BackupFiles(
            BackupFolders.For(root, provider.GetRequiredService<ICurrentUser>().UserId),
            provider.GetRequiredService<TimeProvider>()
        ));
        services.AddSingleton<IUserDataEraser>(new BackupEraser(root));
        services.AddScoped<BackupConfiguration>();
        services.AddScoped<BackupDatabase>();
        services.AddScoped<IBackupService, BackupService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<BackupService>());
    }
}
