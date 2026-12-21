using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DayByDay.Planning.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlanningPersistence(this IServiceCollection services)
    {
        services.AddDbContextFactory<PlanningDbContext>(
            (provider, options) =>
                options.UseNpgsql(
                    provider.GetRequiredService<NpgsqlDataSource>(),
                    PlanningDbContext.ConfigurePostgres
                )
        );
        return services;
    }
}
