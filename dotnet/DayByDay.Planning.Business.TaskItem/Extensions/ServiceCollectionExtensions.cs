using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Service;
using DayByDay.Planning.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Planning.Business.TaskItem.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTaskItemBusiness(this IServiceCollection services)
    {
        services.AddPlanningPersistence();
        services.AddScoped<ITaskItemService, TaskItemService>();
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<TaskItemService>()
        );
    }
}
