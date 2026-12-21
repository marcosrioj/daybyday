using DayByDay.Models.Security.Dtos.McpAccess;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetMcpAccess;

internal sealed class GetMcpAccessQueryHandler(McpKeyStore keys, OAuth.OAuthOptions oauth)
    : IRequestHandler<GetMcpAccessQuery, McpAccessDto>
{
    public Task<McpAccessDto> Handle(GetMcpAccessQuery query, CancellationToken ct) =>
        Task.FromResult(keys.Status(Environment.GetEnvironmentVariable("DAY_MCP_HOSTNAME"), oauth.Enabled));
}
