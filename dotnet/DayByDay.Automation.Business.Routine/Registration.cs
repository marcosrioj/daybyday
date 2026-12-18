using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Automation;

public static class Registration
{
    public static IServiceCollection AddRoutineBusiness(this IServiceCollection services)
    {
        services.AddMediatR(o => o.RegisterServicesFromAssembly(typeof(Registration).Assembly));
        return services.AddScoped<RoutineStore>().AddScoped<Execution>().AddScoped<Evaluation>()
            .AddScoped<RoutineService>().AddHostedService<Scheduler>();
    }
}
