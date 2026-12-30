using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Models.Messages.Dtos.Admin;
using DayByDay.Security.Business.Session.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Sms.Controllers;

// The service numbers and the state of text messages. No text, phone of a person or credential is ever in an answer.
[ApiController]
[AdminOnly]
[Route("api/admin/messages/sms")]
public sealed class SmsAdminController(ISmsAdminService service) : ControllerBase
{
    [HttpGet]
    public Task<SmsAdminDto> Overview(CancellationToken ct) => service.Overview(ct);

    // Saves a number that was bought and set up at the provider by hand. DayByDay buys, moves and releases none.
    [HttpPost("lines")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> CreateLine(
        [FromBody] SmsLineRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.CreateLine(request, ct));

    [HttpPut("lines/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> UpdateLine(Guid id, [FromBody] SmsLineUpdateRequestDto request, CancellationToken ct) =>
        service.UpdateLine(id, request, ct);

    // Gives the number to one user, or suspends and resumes it for them.
    [HttpPut("lines/{id:guid}/assignment")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> AssignLine(Guid id, [FromBody] SmsAssignmentRequestDto request, CancellationToken ct) =>
        service.AssignLine(id, request, ct);

    [HttpDelete("lines/{id:guid}/assignment")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> EndAssignment(Guid id, CancellationToken ct) => service.EndAssignment(id, ct);

    // After a restore: this installation took the place of the earlier one, so its messages may go again.
    [HttpPost("release")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status502BadGateway, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Release(CancellationToken ct) => service.Release(ct);

    // An amount of the invoice that no message reports.
    [HttpPut("charges")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> RecordCharge([FromBody] SmsChargeRequestDto request, CancellationToken ct) =>
        service.RecordCharge(request, ct);

    // Runs now what the worker of the host does every minute.
    [HttpPost("maintenance")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Maintain(CancellationToken ct) => service.Maintain(ct);
}
