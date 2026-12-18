using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Options;
using DayByDay.Operations.Business.Backup.Service;
using DayByDay.Operations.Common.Persistence.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Operations.Business.Backup.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBackupBusiness(this IServiceCollection services)
    {
        services.AddOperationsPersistence();
        services
            .AddOptions<BackupOptions>()
            .Configure<IConfiguration>(
                (options, configuration) =>
                {
                    options.Path = configuration["BACKUP_ROOT"] ?? options.Path;
                    options.Hours = configuration.GetValue("BACKUP_HOURS", options.Hours);
                }
            )
            .Validate(options => !string.IsNullOrWhiteSpace(options.Path) && options.Hours is >= 1 and <= 168)
            .ValidateOnStart();
        services.AddScoped<IBackupService, BackupService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<BackupService>());
    }
}
