using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.Repositories;
using DayByDay.Automation.Common.Persistence.Transactions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DayByDay.Automation.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAutomationPersistence(this IServiceCollection services)
    {
        services.TryAddScoped(provider => provider.GetRequiredService<NpgsqlDataSource>().CreateConnection());
        services.TryAddScoped<IAutomationTransaction, AutomationTransaction>();
        services.TryAddScoped<IRoutineRepository, RoutineRepository>();
        return services;
    }
}
