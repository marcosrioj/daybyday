using System.Text.Json;
using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.OAuth.Controllers;

[ApiController]
[Route("api/oauth")]
public sealed class OAuthController(IOAuthService service) : ControllerBase
{
    // The browser of a client opens this address. A bad client or redirect URI is shown here, never redirected to.
    [AllowAnonymous]
    [HttpGet("authorize")]
    public async Task<IActionResult> Authorize(CancellationToken ct)
    {
        var query = Request.Query;
        string? Value(string name) =>
            query.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;
        try
        {
            var location = await service.Authorize(
                new OAuthAuthorizeRequestDto(
                    Value("client_id"),
                    Value("redirect_uri"),
                    Value("response_type"),
                    Value("scope"),
                    Value("state"),
                    Value("code_challenge"),
                    Value("code_challenge_method"),
                    Value("resource")
                ),
                ct
            );
            return Redirect(location);
        }
        catch (OAuthException error)
        {
            return Failure(error);
        }
    }

    [AllowAnonymous]
    [HttpPost("register")]
    [Consumes("application/json")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Register([FromBody] JsonElement body, CancellationToken ct)
    {
        string[]? List(string name) =>
            body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
                ? value
                    .EnumerateArray()
                    .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString()! : "")
                    .ToArray()
                : null;
        string? Text(string name) =>
            body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        try
        {
            if (body.ValueKind != JsonValueKind.Object)
            {
                throw new OAuthException("invalid_client_metadata", "Send a JSON object.");
            }
            var json = await service.Register(
                new OAuthRegistrationDto(
                    Text("client_name"),
                    List("redirect_uris"),
                    Text("token_endpoint_auth_method"),
                    List("grant_types"),
                    List("response_types")
                ),
                ct
            );
            return Json(json);
        }
        catch (OAuthException error)
        {
            return Failure(error);
        }
    }

    [AllowAnonymous]
    [HttpPost("token")]
    [Consumes("application/x-www-form-urlencoded")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Token(CancellationToken ct)
    {
        var form = await Request.ReadFormAsync(ct);
        string? Value(string name) =>
            form.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;
        try
        {
            var json = await service.Token(
                new OAuthTokenRequestDto(
                    Value("grant_type"),
                    Value("code"),
                    Value("redirect_uri"),
                    Value("client_id"),
                    Value("code_verifier"),
                    Value("refresh_token"),
                    Value("resource"),
                    Value("scope")
                ),
                ct
            );
            return Json(json);
        }
        catch (OAuthException error)
        {
            return Failure(error);
        }
    }

    [AllowAnonymous]
    [HttpPost("revoke")]
    [Consumes("application/x-www-form-urlencoded")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<bool> Revoke(CancellationToken ct)
    {
        var form = await Request.ReadFormAsync(ct);
        return
            form.TryGetValue("token", out var values)
            && values.Count == 1
            && values[0] is { Length: > 0 and <= 256 } token
            ? await service.Revoke(token, ct)
            : true;
    }

    [HttpGet("requests/{id}")]
    public Task<OAuthRequestDto> Pending(string id, CancellationToken ct) => service.Request(id, ct);

    [HttpPost("requests/{id}")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Decide(
        string id,
        [FromBody] OAuthDecisionDto decision,
        CancellationToken ct
    ) => new(await service.Decide(id, decision, ct));

    [HttpGet("connections")]
    public Task<OAuthConnectionPageDto> Connections(CancellationToken ct) => service.Connections(ct);

    [HttpDelete("connections/{id:guid}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Disconnect(Guid id, CancellationToken ct) => service.Disconnect(id, ct);

    // Whether DayByDay is the user's central memory for this assistant.
    [HttpPut("connections/{id:guid}/central-memory")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> SetCentralMemory(
        Guid id,
        [FromBody] CentralMemoryRequestDto request,
        CancellationToken ct
    ) => service.SetCentralMemory(id, request, ct);

    [HttpGet("audit")]
    public Task<OAuthAuditPageDto> Audit(CancellationToken ct) => service.Audit(ct);

    private ContentResult Json(string json) =>
        new()
        {
            Content = json,
            ContentType = "application/json",
            StatusCode = 200,
        };

    // RFC 6749 section 5.2. A client library reads these two members.
    private ContentResult Failure(OAuthException error) =>
        new()
        {
            Content = JsonSerializer.Serialize(
                new Dictionary<string, string>
                {
                    ["error"] = error.Error,
                    ["error_description"] = error.Description,
                }
            ),
            ContentType = "application/json",
            StatusCode = error.Status,
        };
}
