using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetMcpAccess;

// Every user has an address of their own, and only their own connections work there.
internal sealed class GetMcpAccessQueryHandler(OAuthOptions oauth, ICurrentUser user)
    : IRequestHandler<GetMcpAccessQuery, McpAccessDto>
{
    public Task<McpAccessDto> Handle(GetMcpAccessQuery query, CancellationToken ct) =>
        Task.FromResult(new McpAccessDto(oauth.ResourceFor(user.UserId), oauth.Enabled));
}
