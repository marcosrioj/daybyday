using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Assistant.Business.OpenAi.Controllers;

[ApiController]
[Route("api/openai")]
public sealed class OpenAiController(IOpenAiService service) : ControllerBase
{
    [HttpGet]
    public Task<OpenAiStatusDto> Status(CancellationToken ct) => service.Status(ct);

    [HttpGet("models")]
    public Task<OpenAiModelDto[]> Models([FromQuery] string provider, CancellationToken ct) =>
        service.Models(provider, ct);

    [HttpPut("settings")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Configure([FromBody] OpenAiSettingsRequestDto request, CancellationToken ct) =>
        service.Configure(request, ct);

    [HttpPost("chatgpt/connect")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> ConnectChatGpt(CancellationToken ct) => new(await service.BeginChatGpt(ct));

    [HttpDelete("chatgpt")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> DisconnectChatGpt(CancellationToken ct) => service.DisconnectChatGpt(ct);

    [HttpPut("platform/key")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> SavePlatformKey([FromBody] OpenAiKeyRequestDto request, CancellationToken ct) =>
        service.SavePlatformKey(request, ct);

    [HttpDelete("platform/key")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> RemovePlatformKey(CancellationToken ct) => service.RemovePlatformKey(ct);
}
