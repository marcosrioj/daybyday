using System.Globalization;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Entities;
using Twilio.Security;

namespace DayByDay.Messages.Business.Conversation.Twilio;

// Checks and reads what Twilio posts. The signature covers the public address and every field, also those that Twilio adds
// one day, so all of them go into the check and only known ones are read.
internal sealed partial class TwilioSignals(TwilioOptions options) : ISmsSignals
{
    private const string Signature = "X-Twilio-Signature";
    private const string Settings = "X-Twilio-Webhooks-Signature-Settings";
    private const int MaxFields = 100;

    public InboundSms ReadInbound(SmsCallback callback)
    {
        var fields = Verify(callback, options.InboundUrl);
        var id = Read(fields, "MessageSid");
        var from = Read(fields, "From");
        var to = Read(fields, "To");
        if (!TwilioSms.MessageSid().IsMatch(id) || !Phone().IsMatch(to) || from.Length is 0 or > 32)
        {
            throw ApiErrorException.Denied;
        }
        return new(
            LineEntry.Twilio,
            options.AccountSid!,
            id,
            Read(fields, "MessagingServiceSid") is { Length: > 0 } service ? service : null,
            from,
            to,
            Read(fields, "Body"),
            Number(fields, "NumMedia") ?? 0,
            Number(fields, "NumSegments") is > 0 and <= 20 and var segments ? segments : 1,
            // Present when the opt-out service of Twilio recognized the word and already answered it.
            Read(fields, "OptOutType").ToUpperInvariant() switch
            {
                "STOP" => ControlRules.Stop,
                "START" => ControlRules.Start,
                "HELP" => ControlRules.Help,
                _ => null,
            }
        );
    }

    public (string Account, SmsReport Report) ReadStatus(SmsCallback callback)
    {
        if (!SmsWebhook.IsReference(callback.Reference))
        {
            throw ApiErrorException.Denied;
        }
        var fields = Verify(callback, options.StatusUrl(callback.Reference!));
        var id = Read(fields, "MessageSid");
        if (!TwilioSms.MessageSid().IsMatch(id))
        {
            throw ApiErrorException.Denied;
        }
        return (
            options.AccountSid!,
            new(id, Read(fields, "MessageStatus").ToLowerInvariant(), Number(fields, "ErrorCode"))
        );
    }

    private Dictionary<string, string> Verify(SmsCallback callback, string? url)
    {
        if (
            url == null
            || options.SigningSecret == null
            || options.AccountSid == null
            || callback.Fields.Count is 0 or > MaxFields
            || !callback.Headers.TryGetValue(Signature, out var signature)
            || signature.Length is 0 or > 200
        )
        {
            throw ApiErrorException.Denied;
        }
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in callback.Fields)
        {
            // Twilio sends each field once. A second one could be read by another part than the one that checked it.
            if (!fields.TryAdd(name, value))
            {
                throw ApiErrorException.Denied;
            }
        }
        var valid = callback.Headers.TryGetValue(Settings, out var settings)
            ? new RequestValidator(options.SigningSecret).Validate(
                url,
                fields,
                signature,
                RequestValidator.GetSignatureAlgorithm(settings)
            )
            : new RequestValidator(options.SigningSecret).Validate(url, fields, signature);
        return valid && Read(fields, "AccountSid") == options.AccountSid
            ? fields
            : throw ApiErrorException.Denied;
    }

    private static string Read(Dictionary<string, string> fields, string name) =>
        fields.GetValueOrDefault(name, "");

    private static int? Number(Dictionary<string, string> fields, string name) =>
        int.TryParse(Read(fields, name), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    [GeneratedRegex(@"\A\+[1-9][0-9]{7,14}\z")]
    private static partial Regex Phone();
}
