using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

public static class McpServerExtensions
{
    public static void AddDayByDayMcp(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped(provider => McpInvocation.Current(Http(provider)));
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            MaxDepth = 12,
        };
        json.MakeReadOnly(populateMissingResolver: true);
        services
            .AddMcpServer(options => options.ServerInfo = About)
            .WithHttpTransport(options =>
            {
                options.SessionMode = HttpServerSessionMode.Stateless;
                options.ConfigureSessionOptions = Instruct;
            })
            .WithTools<PlanningTools>(json)
            .WithTools<PlannerTools>(json)
            .WithTools<QuestionTools>(json)
            .WithTools<ActivityTools>(json)
            .WithTools<OverviewTools>(json)
            .WithTools<MessageTools>(json)
            .WithTools<MailboxTools>(json)
            .WithRequestFilters(filters =>
                filters
                    .AddListToolsFilter(next =>
                        async (context, ct) =>
                        {
                            var list = await next(context, ct);
                            var scopes = McpPrincipal.Current(Http(context.Services)).Scopes;
                            list.Tools = list
                                .Tools.Where(tool => McpAccess.Allows(scopes, tool.Name))
                                .Select(McpSchemas.Refine)
                                .ToList();
                            return list;
                        }
                    )
                    .AddCallToolFilter(next =>
                        async (context, ct) =>
                        {
                            var http = Http(context.Services);
                            var invocation = McpInvocation.Current(http);
                            if (invocation.Action != context.Params?.Name)
                            {
                                throw ApiErrorException.Denied;
                            }

                            Func<Task<CallToolResult>> dispatch = async () => await next(context, ct);
                            if (invocation is { Action: McpCentralMemory.Tool, Rejected: null })
                            {
                                try
                                {
                                    invocation.Assistant = await McpCentralMemory.Prepare(
                                        http,
                                        context.Server,
                                        context.Params,
                                        ct
                                    );
                                }
                                catch (Exception error)
                                    when (error is not (InputRequiredException or OperationCanceledException))
                                {
                                    // The call fails like any other, with an entry in the activity.
                                    dispatch = () => Task.FromException<CallToolResult>(error);
                                }
                            }

                            var service = http.RequestServices.GetRequiredService<IActivityService>();
                            return await invocation.Execute(http.Request, service, dispatch, ct);
                        }
                    )
            );
    }

    // What a client shows its user about this server.
    private static Implementation About { get; } =
        new()
        {
            Name = "DayByDay",
            Title = "DayByDay",
            Version = typeof(McpServerExtensions).Assembly.GetName().Version!.ToString(),
            Description =
                "The memory and planner that a person shares with their assistants. The memory is their questions and answers, grouped by tags. DayByDay encrypts questions and answers with a key for each user.",
        };

    // Each connection gets the text for its user, its answer and its permissions. The SDK runs this for every request, and
    // only the two that return the text need the user's rules and encryption from the database.
    private static async Task Instruct(HttpContext http, McpServerOptions options, CancellationToken ct)
    {
        if (!McpAccess.ReturnsInstructions(http))
        {
            return;
        }
        var principal = McpPrincipal.Current(http);
        var settings = await http.RequestServices.GetRequiredService<IMcpAccessService>().Settings(ct);
        var encryption = await http.RequestServices.GetRequiredService<IEncryptionService>().Status(ct);
        options.ServerInstructions = McpInstructions.Build(
            principal.CentralMemory,
            principal.Scopes,
            settings.Rules,
            encryption.Encrypted
        );
    }

    private static HttpContext Http(IServiceProvider? provider) =>
        provider?.GetRequiredService<IHttpContextAccessor>().HttpContext ?? throw ApiErrorException.Denied;
}
