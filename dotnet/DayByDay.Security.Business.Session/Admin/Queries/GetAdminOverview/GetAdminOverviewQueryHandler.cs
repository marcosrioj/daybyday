using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Models.Security.Dtos.Admin;
using DayByDay.Security.Business.Session.Admin.Queries.GetStorage;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Queries.GetAdminOverview;

internal sealed class GetAdminOverviewQueryHandler(
    AdminCounts counts,
    DatabaseVariables variables,
    OAuthOptions oauth,
    IObjectStore store,
    IEnumerable<IStorageArea> areas
) : IRequestHandler<GetAdminOverviewQuery, AdminOverviewDto>
{
    public async Task<AdminOverviewDto> Handle(GetAdminOverviewQuery query, CancellationToken ct)
    {
        var totals = await counts.Read(ct);
        variables.Invalidate();
        var port = int.TryParse(Environment.GetEnvironmentVariable("DAY_MCP_PORT"), out var number)
            ? number
            : 8081;
        return new AdminOverviewDto(
            totals.Members,
            totals.DisabledMembers,
            totals.AssistantConnections,
            variables.Flag(Variables.Signup),
            variables.Flag(Variables.OAuth),
            variables.Flag(Variables.McpStaticKey),
            variables.Flag(Variables.Sync),
            totals.SavedVariables,
            new DeploymentDto(
                oauth.AuthorizeBase,
                oauth.Issuer,
                port,
                Environment.GetEnvironmentVariable("DAY_CHATGPT_CALLBACK_ADDRESS") == "0.0.0.0"
            ),
            await GetStorageQueryHandler.Describe(store, areas, ct)
        );
    }
}
