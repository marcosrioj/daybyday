using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Assistant.Business.OpenAi.Controllers;
using DayByDay.Assistant.Business.OpenAi.Extensions;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Knowledge.Business.Question.Controllers;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Mail.Business.Message;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Controllers;
using DayByDay.Mail.Business.Message.Extensions;
using DayByDay.Models.Security.Constants;
using DayByDay.Operations.Business.Backup.Controllers;
using DayByDay.Operations.Business.Backup.Extensions;
using DayByDay.Planning.Business.Overview.Extensions;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Controllers;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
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
        services.AddSingleton(provider => new GoogleCalendarCredentials(
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        services.AddSingleton(provider => new MemberCalendarCredentials(
            provider.GetRequiredService<IGoogleGrantVault>(),
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        // A request reads Google as the user it acts for.
        services.AddScoped<IGoogleCalendarCredentials, UserCalendarCredentials>();
        services.AddSingleton<IGoogleOccurrenceCredentials>(provider => new GoogleOccurrenceCredentials(
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        services.AddSingleton<IGoogleConnection>(provider => new GoogleConnection(
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient(),
            provider.GetRequiredService<IUserDirectory>(),
            provider.GetRequiredService<IGoogleGrantVault>()
        ));
        services.AddScoped<IGoogleMailCredentials, UserMailCredentials>();
        services.AddSingleton(provider => new GoogleMailCredentials(
            provider.GetRequiredService<GoogleGrantStore>(),
            provider.GetRequiredService<GoogleCalendarCredentials>()
        ));
        services.AddActivityBusiness();
        services.AddBackupBusiness();
        services.AddOpenAiBusiness();
        services.AddMessageBusiness();
        services.AddQuestionBusiness();
        services.AddTaskItemBusiness();
        services.AddScoped<IAttachmentOwners, QuestionAttachmentOwners>();
        services.AddScoped<IQuestionHistorySource, QuestionHistorySource>();
        services.AddOverviewBusiness();
        services.AddSessionBusiness();
        return services;
    }

    public static IServiceCollection AddWebServices(this IServiceCollection services)
    {
        services.AddScoped<RequestCorrelation>();
        // One instance serves both: sign-in and the cookie check use the class, disabling and removing a user use the interface.
        services.AddSingleton<BrowserSessions>();
        services.AddSingleton<IUserSessions>(provider => provider.GetRequiredService<BrowserSessions>());
        services.AddSingleton<OAuthRateLimits>();
        services
            .AddAuthentication(OwnerAuthentication.Name)
            .AddScheme<AuthenticationSchemeOptions, OwnerAuthentication>(OwnerAuthentication.Name, _ => { });
        services.AddAuthorization(options =>
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()
        );
        services
            .AddControllers()
            .AddApplicationPart(typeof(BackupController).Assembly)
            .AddApplicationPart(typeof(CalendarController).Assembly)
            .AddApplicationPart(typeof(OpenAiController).Assembly)
            .AddApplicationPart(typeof(MailController).Assembly)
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
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer(HttpContract.DescribeSecurity);
            options.AddOperationTransformer(BackupFileContract.Describe);
            options.AddOperationTransformer(HttpContract.DescribeOperation);
            options.AddSchemaTransformer(HttpContract.DescribeSchema);
        });
        services.AddDayByDayMcp();
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                // Fixed windows report the time left until the next window opens. Never answer with zero.
                var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after)
                    ? Math.Max(1, (int)Math.Ceiling(after.TotalSeconds))
                    : RateWindow.Seconds;
                await WriteRateLimited(
                    context.HttpContext,
                    wait,
                    Limit(Partition(context.HttpContext).Split('|')[0]),
                    ct
                );
            };
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    Partition(context),
                    name => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Limit(name.Split('|')[0]),
                        Window = TimeSpan.FromSeconds(RateWindow.Seconds),
                    }
                )
            );
        });
    }

    // The 429 answer, shared by the framework's limiter and the OAuth address and client limits.
    internal static async Task WriteRateLimited(
        HttpContext context,
        int wait,
        int limit,
        CancellationToken ct
    )
    {
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = wait.ToString(CultureInfo.InvariantCulture);
        var correlation = context.RequestServices.GetRequiredService<RequestCorrelation>().Id;
        await context.Response.WriteAsJsonAsync(
            new RateLimitErrorResult(
                "rate_limit",
                "rate_limit",
                new(correlation),
                ApiErrorCatalog.RateLimited,
                wait,
                limit,
                RateWindow.Label
            ),
            ct
        );
    }

    // The per-minute request quota of each partition. MCP and Gmail pushes share the default of 60.
    private static int Limit(string partition) =>
        partition switch
        {
            "local" or "web" => 600,
            "local-entry" or "web-entry" => 30,
            "oauth" => OAuthRateLimits.Ceiling,
            _ => 60,
        };

    private static string Partition(HttpContext context)
    {
        var remote = McpIngress.IsConnector(context);
        if (remote && context.RequestServices.GetRequiredService<McpIngress>().MachineTarget(context))
        {
            return OAuthRoutes.IsMachine(context.Request.Path.Value, context.Request.Method) ? "oauth"
                : context.Request.Path == MailPush.Path || context.Request.Path == SyncPush.Path ? "push"
                : "mcp";
        }
        if (OAuthRoutes.IsMachine(context.Request.Path.Value, context.Request.Method))
        {
            return "oauth";
        }
        if (!remote && context.Request.Path.Value == McpAccess.Path)
        {
            return "mcp";
        }
        // Use the matched action so MVC's trailing-slash and case variants share the same limit.
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (
            action?.ControllerTypeInfo.AsType() == typeof(SessionController)
            && action.ActionName
                is nameof(SessionController.Login)
                    or nameof(SessionController.Setup)
                    or nameof(SessionController.Callback)
        )
        {
            return remote ? "web-entry" : "local-entry";
        }
        var name = remote ? "web" : "local";
        // Each signed-in user has their own quota, so one person's load cannot lock the others out.
        var cookie = context.Request.Cookies[SessionCookies.Owner];
        return
            context
                .RequestServices.GetService<BrowserSessions>()
                ?.Lookup(context.Request.Host.Value ?? "", cookie)
                is { } session
            ? $"{name}|{session.User:N}"
            : name;
    }

    private static class RateWindow
    {
        public const int Seconds = 60;
        public const string Label = "1 minute";
    }

    private static ApiErrorResult Error(HttpContext context, string code) =>
        ApiErrorResult.Create(code, context.RequestServices.GetRequiredService<RequestCorrelation>().Id);
}
