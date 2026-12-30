using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Sms.Controllers;

// Reached only through the private connector, on the machine hostname. Nobody is signed in: the feature checks the
// signature of the provider over the public address and every field. The empty answer tells the provider to write nothing
// to the person.
[ApiController]
[AllowAnonymous]
[Route("api/sms")]
[Consumes(Form)]
public sealed class SmsWebhookController(ISmsWebhookService service) : ControllerBase
{
    private const string Form = "application/x-www-form-urlencoded";
    private const string Xml = "text/xml";
    private const string Nothing = "<Response/>";

    [HttpPost("inbound")]
    [RequestSizeLimit(SmsWebhook.MaxBytes)]
    [RequestFormLimits(KeyLengthLimit = 200, ValueLengthLimit = SmsWebhook.MaxBytes, ValueCountLimit = 200)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status403Forbidden, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, Xml)]
    public async Task<ContentResult> Receive(CancellationToken ct)
    {
        await service.Receive(await SmsForm.Read(Request, null, ct), ct);
        return Content(Nothing, Xml);
    }

    [HttpPost("status/{reference}")]
    [RequestSizeLimit(SmsWebhook.MaxBytes)]
    [RequestFormLimits(KeyLengthLimit = 200, ValueLengthLimit = SmsWebhook.MaxBytes, ValueCountLimit = 200)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status403Forbidden, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, Xml)]
    public async Task<ContentResult> Report(string reference, CancellationToken ct)
    {
        await service.Report(await SmsForm.Read(Request, reference, ct), ct);
        return Content(Nothing, Xml);
    }
}
