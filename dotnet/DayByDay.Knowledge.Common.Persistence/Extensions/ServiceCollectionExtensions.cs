using DayByDay.Knowledge.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DayByDay.Knowledge.Common.Persistence.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddKnowledgePersistence(this IServiceCollection services)
    {
        services.AddDbContextFactory<KnowledgeDbContext>(
            (provider, options) =>
                options.UseNpgsql(
                    provider.GetRequiredService<NpgsqlDataSource>(),
                    KnowledgeDbContext.ConfigurePostgres
                )
        );
        return services;
    }
}
