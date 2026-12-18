using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Models.Knowledge.Dtos.Question;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DayByDay.Knowledge.Business.Question.Controllers;

[ApiController]
[Route("api/questions")]
public sealed class QuestionController(IQuestionService service) : ControllerBase
{
    private string Source => Request.Headers.ContainsKey("Authorization") ? "api" : "web";

    [HttpGet]
    public Task<QuestionPageDto> List(
        CancellationToken ct,
        [FromQuery] string? search = null,
        [FromQuery] string? tag = null,
        [FromQuery] bool unanswered = false,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 25
    ) => service.List(search, tag, unanswered, offset, limit, ct);

    [HttpGet("tags")]
    public Task<QuestionTagPageDto> Tags(
        CancellationToken ct,
        [FromQuery] string? search = null,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50
    ) => service.Tags(search, offset, limit, ct);

    [HttpGet("{id:guid}")]
    public Task<QuestionDto> Get(Guid id, CancellationToken ct) => service.Get(id, ct);

    [HttpPost]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> Create(
        [FromBody] QuestionCreateRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.Create(request, Source, ct));

    [HttpPut("{id:guid}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Update(Guid id, [FromBody] QuestionUpdateRequestDto request, CancellationToken ct) =>
        service.Update(id, request, Source, ct);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(Guid id, [FromQuery, BindRequired] int version, CancellationToken ct) =>
        service.Delete(id, version, ct);
}
