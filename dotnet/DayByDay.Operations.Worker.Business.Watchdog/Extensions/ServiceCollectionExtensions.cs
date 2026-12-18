using DayByDay.Operations.Common.Persistence.Extensions;
using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using DayByDay.Operations.Worker.Business.Watchdog.HostedServices;
using DayByDay.Operations.Worker.Business.Watchdog.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Operations.Worker.Business.Watchdog.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWatchdogBusiness(this IServiceCollection services)
    {
        services.AddOperationsPersistence();
        services.AddScoped<IWatchdogProcessorService, WatchdogProcessorService>();
        services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<WatchdogProcessorService>()
        );
        return services.AddHostedService<WatchdogHostedService>();
    }
}
