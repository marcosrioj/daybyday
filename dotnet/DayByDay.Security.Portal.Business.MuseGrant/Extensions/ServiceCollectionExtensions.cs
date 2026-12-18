using DayByDay.Security.Portal.Business.MuseGrant.Abstractions;
using DayByDay.Security.Portal.Business.MuseGrant.Queries.GetMuseGrant;
using DayByDay.Security.Portal.Business.MuseGrant.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Portal.Business.MuseGrant.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMuseGrantBusiness(this IServiceCollection services)
    {
        services.AddScoped<IMuseGrantService, MuseGrantService>();
        services.AddMediatR(options => options.RegisterServicesFromAssemblyContaining<MuseGrantsGetMuseGrantQueryHandler>());
        return services;
    }
}
