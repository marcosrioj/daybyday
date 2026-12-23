using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Models.Knowledge.Dtos.Question;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Knowledge.Business.Question.Controllers;

[ApiController]
[Route("api/questions")]
public sealed class QuestionPatchController(IQuestionPatchService service) : ControllerBase
{
    // A field that is left out stays as it is, and a null answer opens the question again.
    [HttpPatch("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Patch(Guid id, [FromBody] QuestionPatchDto request, CancellationToken ct) =>
        service.Patch(id, request, "web", ct);
}
