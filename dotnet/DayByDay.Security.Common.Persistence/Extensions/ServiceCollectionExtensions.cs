using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
        return services;
    }
}
