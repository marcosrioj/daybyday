using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Planning.Business.TaskItem.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Mail.Business.Message.Controllers;

[ApiController]
[Route("api/mail")]
public sealed class MailController(IMailService service) : ControllerBase
{
    [HttpGet]
    public Task<MailStatusDto> Status(CancellationToken ct) => service.Status(ct);

    [HttpGet("notifications")]
    [ProducesResponseType<MailNotificationDto[]>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    public Task<MailNotificationDto[]> Notifications(CancellationToken ct) => service.Notifications(ct);

    [HttpPut("notifications/read")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    public Task<bool> MarkNotificationsRead(
        [FromBody] MailNotificationsReadRequestDto request,
        CancellationToken ct
    ) => service.MarkNotificationsRead(request, ct);

    [HttpPost("messages")]
    [RequestSizeLimit(MailLimits.MaxRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Send([FromBody] MailSendRequestDto request, CancellationToken ct) =>
        new(await service.SendMessage(request, ct));

    [HttpPut("settings")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Configure([FromBody] MailSettingsRequestDto request, CancellationToken ct) =>
        service.Configure(request, ct);

    [HttpPost("watch")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Watch(CancellationToken ct) => service.Watch(ct);

    [HttpDelete("watch")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> StopWatch(CancellationToken ct) => service.StopWatch(ct);

    // Reached only through the private connector. The service verifies the Pub/Sub OIDC token.
    [AllowAnonymous]
    [HttpPost("push")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status401Unauthorized, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status403Forbidden, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Receive([FromBody] MailPushRequestDto request, CancellationToken ct)
    {
        // Records that sorting creates keep mail as their source. The token alone would read as an assistant.
        HttpContext.Items[WriteSource.ItemKey] = WriteSource.Mail;
        return service.Receive(request, Request.Headers.Authorization.ToString(), ct);
    }
}
