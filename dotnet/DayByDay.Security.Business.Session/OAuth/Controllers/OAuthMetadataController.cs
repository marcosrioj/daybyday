using DayByDay.Security.Business.Session.OAuth.Abstractions;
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
        Content(await service.Metadata("resource", ct), "application/json");

    // RFC 8414: the endpoints, the PKCE method and the scopes of the server.
    [AllowAnonymous]
    [HttpGet(".well-known/oauth-authorization-server")]
    public async Task<ContentResult> Server(CancellationToken ct) =>
        Content(await service.Metadata("server", ct), "application/json");
}
