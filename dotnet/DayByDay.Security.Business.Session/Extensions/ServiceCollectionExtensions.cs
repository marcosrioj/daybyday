using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Notifications;
using DayByDay.Security.Business.Session.Queries.GetSession;
using DayByDay.Security.Business.Session.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Business.Session.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSessionBusiness(this IServiceCollection services)
    {
        services.AddScoped<VaultUnlockNotifier>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddMediatR(options =>
            options.RegisterServicesFromAssemblyContaining<SessionsGetSessionQueryHandler>()
        );
        return services;
    }
}
