using DayByDay.Security.Business.WebAuthn.Abstractions;
using DayByDay.Security.Business.WebAuthn.Protocol;
using DayByDay.Security.Business.WebAuthn.Queries.GetFactorStatus;
using DayByDay.Security.Business.WebAuthn.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Business.WebAuthn.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWebAuthnBusiness(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IWebAuthnCeremony, WebAuthnCeremony>();
        services.AddScoped<IWebAuthnService, WebAuthnService>();
        services.AddMediatR(options =>
            options.RegisterServicesFromAssemblyContaining<WebAuthnGetFactorStatusQueryHandler>()
        );
        return services;
    }
}
