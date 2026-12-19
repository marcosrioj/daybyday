using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Service;
using DayByDay.Operations.Business.Backup.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Operations.Business.Backup.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBackupBusiness(this IServiceCollection services)
    {
        services.AddSingleton<BackupGate>();
        services.AddSingleton(provider => new BackupFiles(
            Environment.GetEnvironmentVariable("DAY_BACKUP_DIR") ?? "/run/backups",
            provider.GetRequiredService<TimeProvider>()
        ));
        services.AddScoped<BackupConfiguration>();
        services.AddScoped<BackupDatabase>();
        services.AddScoped<IBackupService, BackupService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<BackupService>());
    }
}
