using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Memory.Common.Persistence.Retention;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DayByDay.Memory.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMemoryPersistence(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddLogging();
        services.AddSingleton<QuestionHistoryRetention>();
        services.AddDbContextFactory<MemoryDbContext>(
            (provider, options) =>
                options
                    .UseNpgsql(
                        provider.GetRequiredService<NpgsqlDataSource>(),
                        MemoryDbContext.ConfigurePostgres
                    )
                    .AddInterceptors(provider.GetRequiredService<QuestionHistoryRetention>())
        );
        return services;
    }
}
