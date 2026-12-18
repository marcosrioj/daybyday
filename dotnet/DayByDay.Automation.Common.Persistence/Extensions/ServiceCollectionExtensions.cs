using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Repositories;
using DayByDay.Automation.Common.Persistence.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DayByDay.Automation.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAutomationPersistence(this IServiceCollection services)
    {
        services.TryAddScoped(provider => provider.GetRequiredService<NpgsqlDataSource>().CreateConnection());
        // Routine and Run register independently. Both use the connection shared with Planning.
        if (!services.Any(service => service.ServiceType == typeof(AutomationDbContext)))
        {
            services.AddDbContext<AutomationDbContext>(
                (provider, options) =>
                    options.UseNpgsql(
                        provider.GetRequiredService<NpgsqlConnection>(),
                        AutomationDbContext.ConfigurePostgres
                    )
            );
        }

        services.TryAddScoped<IAutomationTransaction, AutomationTransaction>();
        services.TryAddScoped<IRoutineRepository, RoutineRepository>();
        return services;
    }
}
