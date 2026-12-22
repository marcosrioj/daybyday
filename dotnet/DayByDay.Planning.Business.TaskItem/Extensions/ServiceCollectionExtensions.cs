using DayByDay.Common.Infrastructure.Storage.Extensions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Service;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Planning.Business.TaskItem.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTaskItemBusiness(this IServiceCollection services)
    {
        // Planning reads and writes the local database. The Google services stay registered under their own
        // types for the import and the synchronization, never as the contract that web and MCP use.
        services.AddPlanningPersistence();
        services.AddObjectStorage();
        services.TryAddSingleton<ICurrentUser, OwnerUser>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<OperationContext>();
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddSingleton(provider => new MemberLimits(provider.GetRequiredService<IVariables>()));
        services.AddSingleton<IUserDataEraser, PlanningEraser>();
        services.AddSingleton<IStorageArea, AttachmentArea>();
        services.AddScoped<TaskStore>();
        services.AddScoped<TasksService>();
        services.AddScoped<IGoogleTasksService>(provider => provider.GetRequiredService<TasksService>());
        services.AddScoped<ITaskPatchService>(provider => provider.GetRequiredService<TasksService>());
        services.AddScoped<ITaskListService, TaskListsService>();
        services.AddScoped<EventStore>();
        services.AddScoped<EventsService>();
        services.AddScoped<ICalendarService>(provider => provider.GetRequiredService<EventsService>());
        services.AddScoped<IEventPatchService>(provider => provider.GetRequiredService<EventsService>());
        services.AddScoped<CalendarService>();
        services.AddScoped<HistoryStore>();
        services.AddScoped<AttachmentStore>();
        services.AddScoped<ITaskChecklistService, TaskChecklistService>();
        services.AddScoped<IRecordHistoryService, RecordHistoryService>();
        services.AddScoped<IAttachmentService, AttachmentService>();
        services.AddScoped<ImportStore>();
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddSingleton(provider => new SyncOptions(provider.GetRequiredService<IVariables>()));
        services.TryAddSingleton<SyncRuns>();
        services.AddScoped<IGoogleSync, GoogleSyncGateway>();
        services.AddScoped(provider => new Lazy<IGoogleSync>(provider.GetRequiredService<IGoogleSync>));
        services.AddScoped<SyncEngine>();
        services.AddScoped<IPlanningSyncService, PlanningSyncService>();
        services.AddScoped<GoogleTasksService>();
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
