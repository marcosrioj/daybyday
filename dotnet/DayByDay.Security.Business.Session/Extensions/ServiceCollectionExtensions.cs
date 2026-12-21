using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Business.Session.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSessionBusiness(this IServiceCollection services)
    {
        services.AddScoped<SignedInUser>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddMediatR(options => options.RegisterServicesFromAssemblyContaining<SessionService>());
        return services;
    }
}
