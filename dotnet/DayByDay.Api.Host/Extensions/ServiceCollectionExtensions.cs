using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Automation.Business.Routine.Controllers;
using DayByDay.Automation.Business.Routine.Extensions;
using DayByDay.Automation.Business.Run.Controllers;
using DayByDay.Automation.Business.Run.Extensions;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Knowledge.Business.Question.Controllers;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Operations.Business.Backup.Controllers;
using DayByDay.Operations.Business.Backup.Extensions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Controllers;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Common.Domain;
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
        services.AddSingleton<GoogleGrantStore>();
        services.AddSingleton<IGoogleCalendarCredentials>(provider => new GoogleCalendarCredentials(
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        services.AddSingleton<IGoogleOccurrenceCredentials>(provider => new GoogleOccurrenceCredentials(
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        services.AddSingleton<IGoogleConnection>(provider => new GoogleConnection(
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        services.AddActivityBusiness();
        services.AddBackupBusiness();
        services.AddQuestionBusiness();
        services.AddRoutineBusiness();
        services.AddRunBusiness();
        services.AddTaskItemBusiness();
        services.AddSessionBusiness();
        return services;
    }

    public static IServiceCollection AddWebServices(this IServiceCollection services)
    {
        services.AddScoped<RequestCorrelation>();
        services
            .AddControllers()
            .AddApplicationPart(typeof(BackupController).Assembly)
            .AddApplicationPart(typeof(RoutineController).Assembly)
            .AddApplicationPart(typeof(RunController).Assembly)
            .AddApplicationPart(typeof(CalendarController).Assembly)
            .AddApplicationPart(typeof(QuestionController).Assembly)
            .AddApplicationPart(typeof(SessionController).Assembly)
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
        services.AddOpenApi(options => options.AddOperationTransformer(BackupFileContract.Describe));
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
