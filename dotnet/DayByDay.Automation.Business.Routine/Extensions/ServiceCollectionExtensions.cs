using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Automation.Business.Routine.Commands.CreateRoutine;
using DayByDay.Automation.Business.Routine.Service;
using DayByDay.Automation.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Automation.Business.Routine.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRoutineBusiness(this IServiceCollection services)
    {
        services.AddAutomationPersistence();
        services.AddScoped<IRoutineService, RoutineService>();
        services.AddScoped<IRoutineNotificationService, RoutineNotificationService>();
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<RoutinesCreateRoutineCommandHandler>()
        );
    }
}
