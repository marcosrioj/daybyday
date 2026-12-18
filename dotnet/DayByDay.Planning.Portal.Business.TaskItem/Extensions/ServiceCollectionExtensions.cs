using DayByDay.Planning.Common.Persistence.Extensions;
using DayByDay.Planning.Portal.Business.TaskItem.Abstractions;
using DayByDay.Planning.Portal.Business.TaskItem.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Planning.Portal.Business.TaskItem.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTaskItemBusiness(this IServiceCollection services)
    {
        services.AddPlanningPersistence();
        services.AddScoped<ITaskItemService, TaskItemService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<TaskItemService>());
    }
}
