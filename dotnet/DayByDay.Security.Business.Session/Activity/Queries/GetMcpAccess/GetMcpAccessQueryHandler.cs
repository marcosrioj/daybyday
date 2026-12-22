using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetMcpAccess;

internal sealed class GetMcpAccessQueryHandler(McpKeyStore keys, OAuth.OAuthOptions oauth, ICurrentUser user)
    : IRequestHandler<GetMcpAccessQuery, McpAccessDto>
{
    public Task<McpAccessDto> Handle(GetMcpAccessQuery query, CancellationToken ct)
    {
        // Every user has their own address. The static key belongs to the owner, so a member sees only the address
        // and whether signing in with OAuth is open.
        var endpoint = McpAddress.Remote(Environment.GetEnvironmentVariable("DAY_MCP_HOSTNAME"), user.UserId);
        return Task.FromResult(
            UserRoles.IsOwner(user.UserId)
                ? keys.Status(endpoint, oauth.Enabled)
                : new McpAccessDto(false, [], endpoint, null, false, oauth.Enabled)
        );
    }
}
