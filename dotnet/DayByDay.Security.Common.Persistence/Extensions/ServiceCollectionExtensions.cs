using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.Guards;
using DayByDay.Security.Common.Persistence.Stores;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Security.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSecurityPersistence(this IServiceCollection services)
    {
        services.TryAddSingleton<ISecurityAuditStore, SecurityAuditStore>();
        services.TryAddSingleton<ISecurityAttemptGuard, SecurityAttemptGuard>();
        services.TryAddScoped<IOwnerEnvelopeStore, OwnerEnvelopeStore>();
        services.TryAddScoped<IMuseGrantStore, MuseGrantStore>();
        return services;
    }
}
