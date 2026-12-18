using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;
using DayByDay.Automation.Business.Run.Evaluation;
using DayByDay.Automation.Business.Run.HostedServices;
using DayByDay.Automation.Business.Run.Persistence;
using DayByDay.Automation.Business.Run.Service;
using DayByDay.Automation.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Automation.Business.Run.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRunBusiness(this IServiceCollection services)
    {
        services.AddAutomationPersistence();
        services.AddScoped<IRunService, RunService>();
        services.AddScoped<IRunStore, RunStore>();
        services.AddScoped<RunEvaluation>();
        services.AddScoped<IRunProcessorService, RunProcessorService>();
        services.AddHostedService<RunScheduler>();
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<RunsProcessDueRunsCommandHandler>()
        );
    }
}
