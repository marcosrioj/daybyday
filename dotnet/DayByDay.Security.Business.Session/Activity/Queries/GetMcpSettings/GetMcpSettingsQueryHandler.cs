using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetMcpSettings;

internal sealed class GetMcpSettingsQueryHandler(IUserDocuments documents, ICurrentUser user)
    : IRequestHandler<GetMcpSettingsQuery, McpSettingsDto>
{
    public Task<McpSettingsDto> Handle(GetMcpSettingsQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(McpSettingsDocument.Read(documents, user.UserId));
    }
}
