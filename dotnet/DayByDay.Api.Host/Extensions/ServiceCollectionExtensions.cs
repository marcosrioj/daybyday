using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Hubs;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Automation.Business.Routine.Controllers;
using DayByDay.Automation.Business.Routine.Extensions;
using DayByDay.Automation.Business.Run.Controllers;
using DayByDay.Automation.Business.Run.Extensions;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Operations.Business.Backup.Controllers;
using DayByDay.Operations.Business.Backup.Extensions;
using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using DayByDay.Operations.Worker.Business.Watchdog.Extensions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.McpGrant.Controllers;
using DayByDay.Security.Business.McpGrant.Extensions;
using DayByDay.Security.Business.Session.Controllers;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Business.WebAuthn.Controllers;
using DayByDay.Security.Business.WebAuthn.Extensions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DayByDay.Api.Host.Extensions;

public static class ServiceCollectionExtensions
{
    private static HttpClient ProviderClient() =>
        new(
            new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                ActivityHeadersPropagator = null,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            }
        )
        {
            Timeout = TimeSpan.FromSeconds(12),
            MaxResponseContentBufferSize = 64 * 1024,
        };

    public static IServiceCollection AddFeatures(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<Vault>();
        services.AddSingleton(provider => new AccessIngress(
            provider.GetRequiredService<Machine>(),
            provider.GetRequiredService<McpIngress>(),
            ProviderClient(),
            provider.GetRequiredService<TimeProvider>()
        ));
        services.AddSingleton<IGoogleCalendarCredentials>(provider => new GoogleCalendarCredentials(
            provider.GetRequiredService<Machine>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        services.AddHttpContextAccessor();
        services.AddSingleton<IGoogleConnection>(provider => new GoogleConnection(
            provider.GetRequiredService<Machine>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient(),
            provider.GetRequiredService<IHttpContextAccessor>()
        ));
        services.AddSecurityPersistence();
        services.AddScoped<IPlanningChangePublisher, PlanningChangePublisher>();
        services.AddRoutineBusiness();
        services.AddRunBusiness();
        services.AddBackupBusiness();
        services.AddWatchdogBusiness();
        services.AddTaskItemBusiness();
        services.AddMcpGrantBusiness();
        services.AddSessionBusiness();
        services.AddWebAuthnBusiness();
        return services;
    }

    public static IServiceCollection AddWebServices(this IServiceCollection services)
    {
        services.AddScoped<RequestCorrelation>();
        services
            .AddControllers()
            .AddApplicationPart(typeof(RoutineController).Assembly)
            .AddApplicationPart(typeof(RunController).Assembly)
            .AddApplicationPart(typeof(BackupController).Assembly)
            .AddApplicationPart(typeof(TaskItemController).Assembly)
            .AddApplicationPart(typeof(McpGrantController).Assembly)
            .AddApplicationPart(typeof(SessionController).Assembly)
            .AddApplicationPart(typeof(WebAuthnController).Assembly)
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.MaxDepth = 12;
                options.JsonSerializerOptions.AllowDuplicateProperties = false;
                options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            })
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(
                    Error(context.HttpContext, "invalid_input")
                )
            );
        services.AddOpenApi();
        services.AddSignalR();
        services.AddDayByDayMcp();
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
                await context.HttpContext.Response.WriteAsJsonAsync(
                    Error(context.HttpContext, "rate_limit"),
                    ct
                );
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    McpIngress.IsConnector(context) || context.Request.Path.StartsWithSegments(McpAccess.Path)
                        ? "mcp"
                        : "local",
                    name => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = name == "mcp" ? 60 : 600,
                        Window = TimeSpan.FromMinutes(1),
                    }
                )
            );
        });
    }

    private static ApiErrorResult Error(HttpContext context, string code) =>
        ApiErrorResult.Create(code, context.RequestServices.GetRequiredService<RequestCorrelation>().Id);
}
