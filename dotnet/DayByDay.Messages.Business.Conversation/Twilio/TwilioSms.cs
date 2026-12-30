using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Entities;
using Twilio.Clients;
using Twilio.Exceptions;
using Twilio.Http;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Rest.Verify.V2.Service;
using Twilio.Types;

namespace DayByDay.Messages.Business.Conversation.Twilio;

// Twilio Programmable Messaging and Verify through the official SDK. Every call checks first that the installation is in live
// mode, so nothing in simulation can reach Twilio even by mistake.
internal sealed partial class TwilioSms(
    TwilioOptions options,
    SmsPolicy policy,
    System.Net.Http.HttpClient http
) : ISmsProvider, IPhoneVerifier
{
    // How many messages one look at the provider's list reads. The newest come first.
    private const int ListLimit = 200;

    public string Name => LineEntry.Twilio;
    public string? Account => options.AccountSid;

    public async Task<SendResult> Send(OutboundSms message)
    {
        // Without an account nothing can be sent, and without a public address no status could come back.
        if (
            !policy.Live
            || !options.HasCredentials
            || options.StatusUrl(message.Reference) is not { } callback
        )
        {
            return new SendResult.Refused(null, Retry: true);
        }
        var (client, transport) = Open();
        try
        {
            var sent = await MessageResource.CreateAsync(
                new CreateMessageOptions(new PhoneNumber(message.To))
                {
                    // The service carries the opt-outs, and From keeps the number fixed. Twilio never picks another.
                    MessagingServiceSid = message.ServiceId,
                    From = new PhoneNumber(message.From),
                    Body = message.Text,
                    StatusCallback = new Uri(callback),
                    ValidityPeriod = (int)message.Validity.TotalSeconds,
                    // The person approved exactly this text.
                    SmartEncoded = false,
                    ShortenUrls = false,
                },
                client
            );
            return Report(sent) is { } report ? new SendResult.Accepted(report) : new SendResult.Uncertain();
        }
        catch (ApiConnectionException error)
        {
            return NeverLeft(error) ? new SendResult.Refused(null, Retry: true) : new SendResult.Uncertain();
        }
        catch (ApiException error)
        {
            return transport.LastResponse?.StatusCode switch
            {
                // Twilio refuses before it takes the message.
                HttpStatusCode.TooManyRequests => new SendResult.Refused(Code(error), Retry: true),
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new SendResult.Refused(
                    Code(error) ?? 20003,
                    Retry: true
                ),
                >= HttpStatusCode.BadRequest
                and < HttpStatusCode.InternalServerError
                and not HttpStatusCode.RequestTimeout => new SendResult.Refused(Code(error), Retry: false),
                // A server error, or a success that cannot be read, says nothing about the message.
                _ => new SendResult.Uncertain(),
            };
        }
    }

    public async Task<SmsReport?> Fetch(string messageId)
    {
        var (client, transport) = Open();
        try
        {
            return Report(await MessageResource.FetchAsync(messageId, client: client));
        }
        catch (ApiException) when (transport.LastResponse?.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (TwilioException)
        {
            throw Unavailable;
        }
    }

    public async Task<SmsReport[]> Find(OutboundSms message, DateTimeOffset since)
    {
        var (client, _) = Open();
        try
        {
            var list = await MessageResource.ReadAsync(
                to: new PhoneNumber(message.To),
                from: new PhoneNumber(message.From),
                dateSentAfter: since.UtcDateTime,
                pageSize: ListLimit,
                limit: ListLimit,
                client: client
            );
            return [.. list.Where(item => item.Body == message.Text).Select(Report).OfType<SmsReport>()];
        }
        catch (TwilioException)
        {
            throw Unavailable;
        }
    }

    public async Task<InboundSms[]> Received(string number, DateTimeOffset since)
    {
        var (client, _) = Open();
        try
        {
            var list = await MessageResource.ReadAsync(
                to: new PhoneNumber(number),
                dateSentAfter: since.UtcDateTime,
                pageSize: ListLimit,
                limit: ListLimit * 5,
                client: client
            );
            return
            [
                // Oldest first, so that START after STOP counts as the later one.
                .. list.OrderBy(item => item.DateSent ?? item.DateCreated)
                    .Where(item =>
                        item.Direction == MessageResource.DirectionEnum.Inbound
                        && item.AccountSid == options.AccountSid
                        && MessageSid().IsMatch(item.Sid ?? "")
                    )
                    .Select(item => new InboundSms(
                        Name,
                        item.AccountSid,
                        item.Sid,
                        string.IsNullOrEmpty(item.MessagingServiceSid) ? null : item.MessagingServiceSid,
                        item.From?.ToString() ?? "",
                        item.To ?? "",
                        item.Body ?? "",
                        Number(item.NumMedia) ?? 0,
                        Number(item.NumSegments) ?? 1,
                        null
                    )),
            ];
        }
        catch (TwilioException)
        {
            throw Unavailable;
        }
    }

    // ---- Verify, a service of its own ----

    public async Task<VerificationStart> Start(string number, string language)
    {
        var (client, transport) = Open();
        try
        {
            var started = await VerificationResource.CreateAsync(
                new CreateVerificationOptions(VerifyService(), number, "sms")
                {
                    Locale = language,
                    RiskCheck = VerificationResource.RiskCheckEnum.Enable,
                },
                client
            );
            return VerificationSid().IsMatch(started.Sid ?? "")
                ? new(started.Sid, null)
                : new(null, "unavailable");
        }
        catch (ApiException error)
        {
            return new(
                null,
                Code(error) switch
                {
                    60203 or 60212 or 20429 => "too_many",
                    60200 or 21211 => "invalid_number",
                    60205 or 21614 => "not_a_mobile",
                    60410 or 60605 or 60606 or 21408 => "blocked",
                    _ when transport.LastResponse?.StatusCode == HttpStatusCode.TooManyRequests => "too_many",
                    _ => "unavailable",
                }
            );
        }
        catch (TwilioException)
        {
            return new(null, "unavailable");
        }
    }

    public async Task<VerificationCheck> Check(string reference, string number, string code)
    {
        var (client, transport) = Open();
        try
        {
            var result = await VerificationCheckResource.CreateAsync(
                new CreateVerificationCheckOptions(VerifyService())
                {
                    VerificationSid = reference,
                    Code = code,
                },
                client
            );
            // The answer has to be about this request and this phone.
            return result.Sid != reference || result.To != number ? VerificationCheck.Unavailable
                : result.Status == "approved" && result.Valid == true ? VerificationCheck.Approved
                : result.Status == "pending" ? VerificationCheck.Wrong
                : VerificationCheck.Ended;
        }
        catch (ApiException)
            when (transport.LastResponse?.StatusCode
                    is HttpStatusCode.NotFound
                        or HttpStatusCode.TooManyRequests
            )
        {
            // Twilio forgets a verification after ten minutes, an approval or too many tries.
            return VerificationCheck.Ended;
        }
        catch (TwilioException)
        {
            return VerificationCheck.Unavailable;
        }
    }

    private string VerifyService() =>
        policy.VerifyService ?? throw new ApiErrorException("sms_not_ready", 409);

    // A client for one call. Its transport remembers the status of the answer, which the SDK leaves out of its error when
    // the body is empty.
    private (TwilioRestClient Client, SystemNetHttpClient Transport) Open()
    {
        if (!policy.Live || !options.HasCredentials)
        {
            throw new ApiErrorException("sms_not_ready", 409);
        }
        var transport = new SystemNetHttpClient(http);
        // The SDK prints requests when TWILIO_LOG_LEVEL is debug. A request holds a phone and a text.
        var client = new TwilioRestClient(
            options.ApiKey,
            options.ApiSecret,
            options.AccountSid,
            httpClient: transport
        )
        {
            LogLevel = "none",
        };
        return (client, transport);
    }

    private static SmsReport? Report(MessageResource message)
    {
        if (!MessageSid().IsMatch(message.Sid ?? ""))
        {
            return null;
        }
        // Zero until Twilio has split the message.
        var segments = Number(message.NumSegments);
        return new(
            message.Sid!,
            message.Status?.ToString() ?? StatusRules.Accepted,
            message.ErrorCode,
            segments > 0 ? segments : null,
            CostRules.Actual(message.Price),
            string.IsNullOrEmpty(message.PriceUnit) ? null : message.PriceUnit.ToUpperInvariant()
        );
    }

    // The connection failed before a request could be written, so the message was not sent.
    private static bool NeverLeft(ApiConnectionException error)
    {
        var reason = (error.InnerException as HttpRequestException)?.HttpRequestError;
        return reason
            is HttpRequestError.NameResolutionError
                or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError;
    }

    private static int? Code(ApiException error) => error.Code > 0 ? error.Code : null;

    private static int? Number(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static ApiErrorException Unavailable => new("sms_provider_unavailable", 502);

    [GeneratedRegex(@"\A(?:SM|MM)[0-9a-f]{32}\z")]
    internal static partial Regex MessageSid();

    [GeneratedRegex(@"\AVE[0-9a-f]{32}\z")]
    private static partial Regex VerificationSid();
}
