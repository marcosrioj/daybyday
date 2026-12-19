using DayByDay.Assistant.Business.ChatGpt.Abstractions;
using DayByDay.Models.Assistant.Dtos.ChatGpt;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Assistant.Business.ChatGpt.Controllers;

[ApiController]
[Route("api/chatgpt")]
public sealed class ChatGptController(IChatGptService service) : ControllerBase
{
    [HttpGet]
    public Task<ChatGptStatusDto> Status(CancellationToken ct) => service.Status(ct);

    [HttpGet("models")]
    public Task<ChatGptModelDto[]> Models(CancellationToken ct) => service.Models(ct);

    [HttpPost("connect")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Connect(CancellationToken ct) => new(await service.Begin(ct));

    [HttpPut("settings")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Configure([FromBody] ChatGptSettingsRequestDto request, CancellationToken ct) =>
        service.Configure(request, ct);

    [HttpDelete]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Disconnect(CancellationToken ct) => service.Disconnect(ct);
}
