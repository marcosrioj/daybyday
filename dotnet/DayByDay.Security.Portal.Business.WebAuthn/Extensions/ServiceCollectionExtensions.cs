using DayByDay.Security.Portal.Business.WebAuthn.Abstractions;
using DayByDay.Security.Portal.Business.WebAuthn.Protocol;
using DayByDay.Security.Portal.Business.WebAuthn.Queries.GetFactorStatus;
using DayByDay.Security.Portal.Business.WebAuthn.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Portal.Business.WebAuthn.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWebAuthnBusiness(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IWebAuthnCeremony, WebAuthnCeremony>();
        services.AddScoped<IWebAuthnService, WebAuthnService>();
        services.AddMediatR(options => options.RegisterServicesFromAssemblyContaining<WebAuthnGetFactorStatusQueryHandler>());
        return services;
    }
}
