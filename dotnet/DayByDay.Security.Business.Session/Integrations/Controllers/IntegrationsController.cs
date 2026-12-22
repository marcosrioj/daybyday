using DayByDay.Models.Security.Dtos.Integrations;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Integrations.Controllers;

// The accounts the signed-in user connects, for every provider.
[ApiController]
[Route("api/integrations")]
public sealed class IntegrationsController(IIntegrationService service) : ControllerBase
{
    [HttpGet]
    public Task<IntegrationDto[]> List(CancellationToken ct) => service.List(ct);

    // Answers the provider's consent page, which sends the browser back to the session callback.
    [HttpPost("{provider}/connect")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Connect(string provider, CancellationToken ct)
    {
        var browser = ConsentCookie.New();
        var url = await service.Connect(
            provider,
            ConsentCookie.Binding(HttpContext, browser),
            ConsentCookie.Origin(HttpContext),
            ct
        );
        ConsentCookie.Write(HttpContext, url, browser);
        return new JsonResult(url);
    }

    [HttpDelete("{provider}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Disconnect(string provider, CancellationToken ct) => service.Disconnect(provider, ct);
}
