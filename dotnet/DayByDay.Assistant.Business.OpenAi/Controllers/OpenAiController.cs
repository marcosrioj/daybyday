using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Assistant.Business.OpenAi.Controllers;

[ApiController]
[Route("api/openai")]
public sealed class OpenAiController(IOpenAiService service) : ControllerBase
{
    [HttpGet]
    public Task<OpenAiStatusDto> Status(CancellationToken ct) => service.Status(ct);
}
