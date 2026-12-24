using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Business.Question.Service;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Knowledge.Business.Question.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddQuestionBusiness(this IServiceCollection services)
    {
        services.AddKnowledgePersistence();
        services.AddHttpContextAccessor();
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddSingleton(provider => new UserLimits(provider.GetRequiredService<IVariables>()));
        services.AddSingleton<IUserDataEraser, KnowledgeEraser>();
        services.AddSingleton<IUserDataSealer, KnowledgeSealer>();
        // Every request reads and writes only the signed-in user's rows.
        services.AddScoped(provider =>
        {
            var db = provider.GetRequiredService<IDbContextFactory<KnowledgeDbContext>>().CreateDbContext();
            var user = provider.GetRequiredService<ICurrentUser>();
            db.UserScope = user.UserId;
            db.Agent = user.Agent;
            return db;
        });
        services.AddScoped<QuestionOperation>();
        services.AddScoped<TagWrites>();
        services.AddScoped<QuestionService>();
        services.AddScoped<IQuestionService>(provider => provider.GetRequiredService<QuestionService>());
        services.AddScoped<IQuestionPatchService>(provider => provider.GetRequiredService<QuestionService>());
        services.AddScoped<IQuestionHistoryService>(provider =>
            provider.GetRequiredService<QuestionService>()
        );
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<QuestionService>()
        );
    }
}
