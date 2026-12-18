using DayByDay.Automation.Business.Routine.Controllers;
using DayByDay.Automation.Business.Routine.Extensions;
using DayByDay.Automation.Business.Run.Controllers;
using DayByDay.Automation.Business.Run.Extensions;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Host.Hubs;
using DayByDay.Host.Mcp;
using DayByDay.Host.Middleware;
using DayByDay.Operations.Business.Backup.Controllers;
using DayByDay.Operations.Business.Backup.Extensions;
using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using DayByDay.Operations.Worker.Business.Watchdog.Extensions;
using DayByDay.Planning.Portal.Business.TaskItem.Controllers;
using DayByDay.Planning.Portal.Business.TaskItem.Extensions;
using DayByDay.Security;
using DayByDay.Security.Common.Persistence.Extensions;
using DayByDay.Security.Portal.Business.MuseGrant.Controllers;
using DayByDay.Security.Portal.Business.MuseGrant.Extensions;
using DayByDay.Security.Portal.Business.Session.Controllers;
using DayByDay.Security.Portal.Business.Session.Extensions;
using DayByDay.Security.Portal.Business.WebAuthn.Controllers;
using DayByDay.Security.Portal.Business.WebAuthn.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ModelContextProtocol.AspNetCore;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

namespace DayByDay.Host.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFeatures(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<Vault>();
        services.AddSecurityPersistence();
        services.AddScoped<IPlanningChangePublisher, PlanningChangePublisher>();
        services.AddRoutineBusiness();
        services.AddRunBusiness();
        services.AddBackupBusiness();
        services.AddWatchdogBusiness();
        services.AddTaskItemBusiness();
        services.AddMuseGrantBusiness();
        services.AddSessionBusiness();
        services.AddWebAuthnBusiness();
        return services;
    }

    public static IServiceCollection AddPortal(this IServiceCollection services)
    {
        services.AddScoped<RequestCorrelation>();
        services.AddControllers()
            .AddApplicationPart(typeof(RoutineController).Assembly)
            .AddApplicationPart(typeof(RunController).Assembly)
            .AddApplicationPart(typeof(BackupController).Assembly)
            .AddApplicationPart(typeof(TaskItemController).Assembly)
            .AddApplicationPart(typeof(MuseGrantController).Assembly)
            .AddApplicationPart(typeof(SessionController).Assembly)
            .AddApplicationPart(typeof(WebAuthnController).Assembly)
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.MaxDepth = 12;
                options.JsonSerializerOptions.AllowDuplicateProperties = false;
                options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            })
            .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context =>
                new BadRequestObjectResult(Error(context.HttpContext, "invalid_input")));
        services.AddOpenApi();
        services.AddSignalR();
        services.AddMcpServer().WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<Muse>().WithResources<Muse>();
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
                await context.HttpContext.Response.WriteAsJsonAsync(Error(context.HttpContext, "rate_limit"), ct);
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Request.Path.StartsWithSegments("/api/mcp") ? "mcp" : "portal",
                    name => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = name == "mcp" ? 60 : 600,
                        Window = TimeSpan.FromMinutes(1)
                    }));
        });
    }

    private static ApiErrorResult Error(HttpContext context, string code) =>
        ApiErrorResult.Create(code, context.RequestServices.GetRequiredService<RequestCorrelation>().Id);
}
