using DayByDay.Memory.Business.Question.Abstractions;
using DayByDay.Memory.Business.Question.Persistence;
using DayByDay.Memory.Business.Question.Service;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Memory.Common.Persistence.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Memory.Business.Question.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddQuestionBusiness(this IServiceCollection services)
    {
        services.AddMemoryPersistence();
        services.AddHttpContextAccessor();
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddSingleton(provider => new UserLimits(provider.GetRequiredService<IVariables>()));
        services.AddSingleton<IUserDataEraser, MemoryEraser>();
        services.AddSingleton<IUserDataSealer, MemorySealer>();
        // Every request reads and writes only the signed-in user's rows.
        services.AddScoped(provider =>
        {
            var db = provider.GetRequiredService<IDbContextFactory<MemoryDbContext>>().CreateDbContext();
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
