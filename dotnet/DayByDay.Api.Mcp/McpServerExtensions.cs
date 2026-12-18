using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

public static class McpServerExtensions
{
    public static void AddDayByDayMcp(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            MaxDepth = 12,
        };
        json.MakeReadOnly(populateMissingResolver: true);
        services
            .AddMcpServer()
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<PlanningTools>(json)
            .WithTools<AutomationTools>(json)
            .WithResources<PlanningTools>()
            .WithRequestFilters(filters =>
                filters
                    .AddListToolsFilter(next =>
                        async (context, ct) =>
                        {
                            var grant = await Authorize(context, ct);
                            var list = await next(context, ct);
                            list.Tools = list
                                .Tools.Where(tool => McpAccess.Allows(grant, tool.Name))
                                .ToList();
                            return list;
                        }
                    )
                    .AddListResourcesFilter(next =>
                        async (context, ct) =>
                        {
                            var grant = await Authorize(context, ct);
                            var list = await next(context, ct);
                            list.Resources = list
                                .Resources.Where(resource => McpAccess.CanRead(grant, resource.Uri))
                                .ToList();
                            return list;
                        }
                    )
                    .AddCallToolFilter(next =>
                        async (context, ct) =>
                        {
                            if (!McpAccess.Allows(await Authorize(context, ct), context.Params?.Name))
                            {
                                throw ApiErrorException.Denied;
                            }

                            var response = await next(context, ct);
                            await Authorize(context, ct);
                            return response;
                        }
                    )
                    .AddReadResourceFilter(next =>
                        async (context, ct) =>
                        {
                            if (!McpAccess.CanRead(await Authorize(context, ct), context.Params?.Uri))
                            {
                                throw ApiErrorException.Denied;
                            }

                            var response = await next(context, ct);
                            await Authorize(context, ct);
                            return response;
                        }
                    )
            );
    }

    private static Task<Grant> Authorize(MessageContext context, CancellationToken ct)
    {
        var services = context.Services ?? throw ApiErrorException.Denied;
        var http = services.GetRequiredService<IHttpContextAccessor>().HttpContext
            ?? throw ApiErrorException.Denied;
        return services
            .GetRequiredService<IMcpGrantStore>()
            .CheckBearer(http.Request.Headers.Authorization.ToString(), ct);
    }
}
