using DayByDay.Operations.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DayByDay.Operations.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOperationsPersistence(this IServiceCollection services)
    {
        if (services.Any(service => service.ServiceType == typeof(OperationsDbContext)))
        {
            return services;
        }

        return services.AddDbContext<OperationsDbContext>(
            (provider, options) =>
                options.UseNpgsql(
                    provider.GetRequiredService<NpgsqlDataSource>(),
                    OperationsDbContext.ConfigurePostgres
                )
        );
    }
}
