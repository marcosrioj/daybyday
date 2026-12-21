using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Service;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Security.Business.Session.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSessionBusiness(this IServiceCollection services)
    {
        // A host that adds the full Security feature replaces both. Until then everything acts for the owner.
        services.TryAddSingleton<ICurrentUser, OwnerUser>();
        services.TryAddSingleton<IGoogleGrantVault, NoGoogleGrants>();
        services.AddScoped<SignedInUser>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddMediatR(options => options.RegisterServicesFromAssemblyContaining<SessionService>());
        return services;
    }
}
