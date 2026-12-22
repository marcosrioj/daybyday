using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Api.Mcp;

// Who an MCP request acts for: the user whose address it used, the assistant that user approved and what it may do.
public sealed record McpPrincipal(Guid UserId, string ClientId, string ClientName, string[] Scopes)
{
    internal static McpPrincipal Current(HttpContext http) =>
        http.Items[typeof(McpPrincipal)] as McpPrincipal ?? throw ApiErrorException.Denied;
}
