using DayByDay.Common.Infrastructure.ApiErrorHandling;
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
        [FromQuery] int limit = 25,
        [FromQuery] Guid? tagId = null,
        [FromQuery] DateTimeOffset? updatedFrom = null,
        [FromQuery] DateTimeOffset? updatedBefore = null,
        [FromQuery] string? sort = null
    ) => service.List(search, tag, unanswered, offset, limit, ct, tagId, updatedFrom, updatedBefore, sort);

    [HttpGet("tags")]
    public Task<QuestionTagPageDto> Tags(
        CancellationToken ct,
        [FromQuery] string? search = null,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50,
        [FromQuery] string? sort = null
    ) => service.Tags(search, offset, limit, ct, sort);

    [HttpGet("tags/{id:guid}")]
    public Task<QuestionTagDetailDto> GetTag(Guid id, CancellationToken ct) => service.GetTag(id, ct);

    [HttpPut("tags/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> UpdateTag(
        Guid id,
        [FromBody] QuestionTagUpdateRequestDto request,
        CancellationToken ct
    ) => service.UpdateTag(id, request, Source, ct);

    [HttpDelete("tags/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status400BadRequest, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> DeleteTag(Guid id, [FromQuery, BindRequired] string revision, CancellationToken ct) =>
        service.DeleteTag(id, revision, Source, ct);

    [HttpGet("{id:guid}")]
    public Task<QuestionDto> Get(Guid id, CancellationToken ct) => service.Get(id, ct);

    [HttpPost]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status400BadRequest, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> Create(
        [FromBody] QuestionCreateRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.Create(request, Source, ct));

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Update(Guid id, [FromBody] QuestionUpdateRequestDto request, CancellationToken ct) =>
        service.Update(id, request, Source, ct);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status400BadRequest, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(Guid id, [FromQuery, BindRequired] int version, CancellationToken ct) =>
        service.Delete(id, version, ct);
}
