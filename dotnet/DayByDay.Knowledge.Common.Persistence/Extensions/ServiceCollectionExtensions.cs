using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Retention;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DayByDay.Knowledge.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    // The owner's ID is the one account whose question history is never trimmed.
    public static IServiceCollection AddKnowledgePersistence(this IServiceCollection services, Guid owner)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddLogging();
        services.AddSingleton(provider => new QuestionHistoryRetention(
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<QuestionHistoryRetention>>(),
            owner
        ));
        services.AddDbContextFactory<KnowledgeDbContext>(
            (provider, options) =>
                options
                    .UseNpgsql(
                        provider.GetRequiredService<NpgsqlDataSource>(),
                        KnowledgeDbContext.ConfigurePostgres
                    )
                    .AddInterceptors(provider.GetRequiredService<QuestionHistoryRetention>())
        );
        return services;
    }
}
