using DayByDay.Planning.Common.Persistence.Abstractions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DayByDay.Planning.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlanningPersistence(this IServiceCollection services)
    {
        // Automation joins this connection to commit the run and its task changes together.
        services.TryAddScoped(provider => provider.GetRequiredService<NpgsqlDataSource>().CreateConnection());
        services.AddDbContext<PlanningDbContext>(
            (provider, options) =>
                options.UseNpgsql(
                    provider.GetRequiredService<NpgsqlConnection>(),
                    PlanningDbContext.ConfigurePostgres
                )
        );
        return services.AddScoped<IPlanningTransaction, PlanningTransaction>();
    }
}
