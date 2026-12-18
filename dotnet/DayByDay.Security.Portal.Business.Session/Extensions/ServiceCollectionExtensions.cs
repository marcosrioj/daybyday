using DayByDay.Security.Portal.Business.Session.Abstractions;
using DayByDay.Security.Portal.Business.Session.Notifications;
using DayByDay.Security.Portal.Business.Session.Queries.GetSession;
using DayByDay.Security.Portal.Business.Session.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Portal.Business.Session.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSessionBusiness(this IServiceCollection services)
    {
        services.AddScoped<VaultUnlockNotifier>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddMediatR(options => options.RegisterServicesFromAssemblyContaining<SessionsGetSessionQueryHandler>());
        return services;
    }
}
