using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.OAuth.Controllers;

[ApiController]
public sealed class OAuthMetadataController(IOAuthService service) : ControllerBase
{
    // RFC 9728: the MCP endpoint names its authorization server here.
    [AllowAnonymous]
    [HttpGet(".well-known/oauth-protected-resource")]
    public async Task<ContentResult> Resource(CancellationToken ct) =>
        Content(await service.Metadata("resource", null, ct), "application/json");

    // The same for one user's address. Only a canonical user ID names an address, so any other spelling is not found.
    [AllowAnonymous]
    [HttpGet(".well-known/oauth-protected-resource/{user}")]
    public async Task<ContentResult> UserResource(string user, CancellationToken ct) =>
        McpAddress.Canonical(user, out var address)
            ? Content(await service.Metadata("resource", address, ct), "application/json")
            : throw new ApiErrorException("mcp_address_unknown", 404);

    // RFC 8414: the endpoints, the PKCE method and the scopes of the server.
    [AllowAnonymous]
    [HttpGet(".well-known/oauth-authorization-server")]
    public async Task<ContentResult> Server(CancellationToken ct) =>
        Content(await service.Metadata("server", null, ct), "application/json");
}
