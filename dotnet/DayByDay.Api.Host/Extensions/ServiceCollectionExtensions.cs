using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Google;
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
using DayByDay.Planning.Business.Overview.Controllers;
using DayByDay.Planning.Business.Overview.Extensions;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Controllers;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Sms.Business.Message;
using DayByDay.Sms.Business.Message.Abstractions;
using DayByDay.Sms.Business.Message.Controllers;
using DayByDay.Sms.Business.Message.Extensions;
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
        // The account providers. Another one is registered here next to Google, with its planning and mail adapters.
        services.AddSingleton<IAccountProvider>(provider => new GoogleAccount(
            GoogleClient.FromEnvironment(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderClient()
        ));
        // Planning and mail reach a provider as the user a request acts for.
        services.AddScoped<UserCredentials>();
        services.AddScoped<IPlanningCredentials>(provider => provider.GetRequiredService<UserCredentials>());
        services.AddScoped<IMailCredentials>(provider => provider.GetRequiredService<UserCredentials>());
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
        services.AddSmsBusiness();
        services.AddScoped<ISmsCaller, RequestCaller>();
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
            .AddAuthentication(BrowserAuthentication.Name)
            .AddScheme<AuthenticationSchemeOptions, BrowserAuthentication>(BrowserAuthentication.Name, _ =>
            { });
        services.AddAuthorization(options =>
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()
        );
        services
            .AddControllers()
            .AddApplicationPart(typeof(BackupController).Assembly)
            .AddApplicationPart(typeof(CalendarController).Assembly)
            .AddApplicationPart(typeof(OpenAiController).Assembly)
            .AddApplicationPart(typeof(MailController).Assembly)
            .AddApplicationPart(typeof(OverviewController).Assembly)
            .AddApplicationPart(typeof(QuestionController).Assembly)
            .AddApplicationPart(typeof(SessionController).Assembly)
            .AddApplicationPart(typeof(SmsController).Assembly)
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

    // The per-minute request quota of each partition. The part after | names whose quota it is, so one user or one
    // address never uses up the quota of the others. Notifications arrive for every user at once.
    private static int Limit(string partition) =>
        partition switch
        {
            "browser" => 600,
            "entry" => 30,
            "oauth" => OAuthRateLimits.Ceiling,
            "push" => 3000,
            "sms" => 600,
            _ => 60,
        };

    private static string Partition(HttpContext context)
    {
        var request = context.Request;
        if (OAuthRoutes.IsMachine(request.Path.Value, request.Method))
        {
            return "oauth";
        }
        if (request.Path == MailPush.Path || request.Path == SyncPush.Path)
        {
            return "push";
        }
        if (SmsWebhook.IsNear(request.Path.Value))
        {
            // By address, so that nobody uses up the quota of the provider with requests that it did not sign.
            return $"sms|{ClientLimitsMiddleware.Address(context)}";
        }
        if (McpAccess.AddressUser(context) is { } address)
        {
            return $"mcp|{address:N}";
        }
        // Use the matched action so MVC's trailing-slash and case variants share the same limit.
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (
            action?.ControllerTypeInfo.AsType() == typeof(SessionController)
            && action.ActionName is nameof(SessionController.Login) or nameof(SessionController.Callback)
        )
        {
            return $"entry|{ClientLimitsMiddleware.Address(context)}";
        }
        return
            context
                .RequestServices.GetService<BrowserSessions>()
                ?.Lookup(request.Host.Value ?? "", request.Cookies[SessionCookies.Session])
                is { } session
            ? $"browser|{session.User:N}"
            : $"browser|{ClientLimitsMiddleware.Address(context)}";
    }

    private static class RateWindow
    {
        public const int Seconds = 60;
        public const string Label = "1 minute";
    }

    private static ApiErrorResult Error(HttpContext context, string code) =>
        ApiErrorResult.Create(code, context.RequestServices.GetRequiredService<RequestCorrelation>().Id);
}
