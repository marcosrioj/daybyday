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
        services.AddKnowledgePersistence(OwnerUser.OwnerId);
        services.AddHttpContextAccessor();
        services.TryAddSingleton<ICurrentUser, OwnerUser>();
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddSingleton(provider => new MemberLimits(provider.GetRequiredService<IVariables>()));
        services.AddSingleton<IUserDataEraser, KnowledgeEraser>();
        // Every request reads and writes only the signed-in user's rows. Code that never asked for a user
        // acts for the owner, as ICurrentUser decides.
        services.AddScoped(provider =>
        {
            var db = provider.GetRequiredService<IDbContextFactory<KnowledgeDbContext>>().CreateDbContext();
            db.UserScope = provider.GetRequiredService<ICurrentUser>().UserId;
            return db;
        });
        services.AddScoped<QuestionOperation>();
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
