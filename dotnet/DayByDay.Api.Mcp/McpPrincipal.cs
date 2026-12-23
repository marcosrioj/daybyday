using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Api.Mcp;

// Who an MCP request acts for: the user whose address it used, the assistant that user approved, what it may do and whether
// the user confirmed DayByDay as their central memory for it.
public sealed record McpPrincipal(
    Guid UserId,
    Guid ConnectionId,
    string ClientId,
    string ClientName,
    string[] Scopes,
    bool? CentralMemory
)
{
    internal static McpPrincipal Current(HttpContext http) =>
        http.Items[typeof(McpPrincipal)] as McpPrincipal ?? throw ApiErrorException.Denied;
}
