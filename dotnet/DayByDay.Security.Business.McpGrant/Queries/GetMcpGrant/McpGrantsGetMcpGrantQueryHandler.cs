using DayByDay.Models.Security.Dtos.McpGrant;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;
using Microsoft.Extensions.Configuration;

namespace DayByDay.Security.Business.McpGrant.Queries.GetMcpGrant;

public sealed class McpGrantsGetMcpGrantQueryHandler(
    IMcpGrantStore grants,
    TimeProvider clock,
    IConfiguration configuration
) : IRequestHandler<McpGrantsGetMcpGrantQuery, McpGrantDto>
{
    public async Task<McpGrantDto> Handle(McpGrantsGetMcpGrantQuery query, CancellationToken ct)
    {
        var (_, grant) = await grants.Read(ct);
        // Keep the expired key ID available for a conditional replacement or revocation.
        return new McpGrantDto
        {
            RemoteEndpoint = configuration["DAY_MCP_HOSTNAME"] is { Length: > 0 } host
                ? $"https://{host}/api/mcp"
                : null,
            Enabled = grant?.IsActive(clock.GetUtcNow()) == true,
            KeyId = grant?.KeyId,
            Scopes = grant?.Scopes ?? [],
            CreatedUtc = grant?.CreatedUtc,
            ExpiresUtc = grant?.ExpiresUtc,
        };
    }
}
