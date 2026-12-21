using DayByDay.Planning.Business.Overview.Abstractions;
using DayByDay.Planning.Business.Overview.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Planning.Business.Overview.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOverviewBusiness(this IServiceCollection services)
    {
        services.AddScoped<IOverviewService, OverviewService>();
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<OverviewService>()
        );
    }
}
