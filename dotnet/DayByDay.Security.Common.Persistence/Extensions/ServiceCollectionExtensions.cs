using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Guards;
using DayByDay.Security.Common.Persistence.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DayByDay.Security.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSecurityPersistence(this IServiceCollection services)
    {
        services.AddDbContextFactory<SecurityDbContext>(
            (provider, options) =>
                options.UseNpgsql(
                    provider.GetRequiredService<NpgsqlDataSource>(),
                    SecurityDbContext.ConfigurePostgres
                )
        );
        services.TryAddSingleton<ISecurityAuditStore, SecurityAuditStore>();
        services.TryAddSingleton<ISecurityAttemptGuard, SecurityAttemptGuard>();
        services.TryAddScoped<IOwnerEnvelopeStore, OwnerEnvelopeStore>();
        services.TryAddScoped<IMcpGrantStore, McpGrantStore>();
        return services;
    }
}
