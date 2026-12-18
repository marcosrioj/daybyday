using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Planning.Business.TaskItem.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTaskItemBusiness(this IServiceCollection services)
    {
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<IGoogleTasksService, GoogleTasksService>();
        AddGoogleClient<GoogleCalendar>(services);
        AddGoogleClient<GoogleTasks>(services);
        AddGoogleClient<GoogleTaskOccurrences>(services);
        return services.AddMediatR(config =>
            config.RegisterServicesFromAssemblyContaining<CalendarService>()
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
}
