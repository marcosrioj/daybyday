using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Business.Question.Service;
using DayByDay.Knowledge.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Knowledge.Business.Question.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddQuestionBusiness(this IServiceCollection services)
    {
        services.AddKnowledgePersistence();
        services.AddHttpContextAccessor();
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
