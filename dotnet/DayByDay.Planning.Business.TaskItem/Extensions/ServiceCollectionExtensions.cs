using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Queries;
using DayByDay.Planning.Business.TaskItem.Service;
using DayByDay.Planning.Common.Persistence.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Planning.Business.TaskItem.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTaskItemBusiness(this IServiceCollection services)
    {
        if (!LocalTaskFixture.Enabled)
        {
            services.Configure<MvcOptions>(options => options.Conventions.Add(new RemoveFixtureRoutes()));
        }
        services.AddPlanningPersistence();
        services.AddScoped<TaskPageReader>();
        services.AddScoped<ITaskItemService, TaskItemService>();
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<IGoogleConnectionService, GoogleConnectionService>();
        services.AddScoped<IGoogleTasksService, GoogleTasksService>();
        AddGoogleClient<GoogleCalendar>(services);
        AddGoogleClient<GoogleTasks>(services);
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<TaskItemService>()
        );
    }

    private static void AddGoogleClient<T>(IServiceCollection services)
        where T : class =>
        services
            .AddHttpClient<T>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize = 2 * 1024 * 1024;
            })
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false,
                    UseProxy = false,
                    ActivityHeadersPropagator = null,
                }
            );

    private sealed class RemoveFixtureRoutes : IApplicationModelConvention
    {
        public void Apply(ApplicationModel application)
        {
            foreach (
                var controller in application
                    .Controllers.Where(c => c.ControllerType == typeof(TaskItemController))
                    .ToArray()
            )
            {
                application.Controllers.Remove(controller);
            }
        }
    }
}
